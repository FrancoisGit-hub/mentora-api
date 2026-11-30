# Lot 14ter, wave 1 code review

Branch `feature/lot_14ter`, 2 commits above origin/main 45b530b (0dbfbf3 feature, 09d1686 evidence).
Reviewed: `git diff origin/main...feature/lot_14ter -- . ":!docs/review"`, 4 files:

- `Mentora.Core/Options/StoreReviewOptions.cs` (new)
- `Mentora.Infrastructure/Services/StoreReviewOptionsValidator.cs` (new)
- `Mentora.API/Program.cs`
- `Mentora.Infrastructure/Services/AuthService.cs`

`docs/review/lot14ter/14ter.1/runtime-evidence.md` was read for context only (decisions 14ter.A to 14ter.F). Read-only review: no build, no run, no database access.

## Summary

The change does what it claims and nothing more. For a configured review email, `RequestOtpAsync` hashes the configured code instead of a random one, keeps the same row (BCrypt hash, 10 minute expiry, attempt counter, invalidation of previous codes) and returns before the mail. Every other path is byte for byte the previous behaviour. Validation covers every rule of 14ter.B with value-free messages and runs before the migrations. The diff contains no email address, no code and no secret (the only 6-digit literals are the refused-code list and the range bounds in a message).

Verdict: **no BLOCKER, no SHOULD**. Five BACKLOG items, none needed before deployment.

## Checks

### 1. Leak paths of the review code

- The code is read once into `plainOtp` (`AuthService.cs:66`) and used only in `BCrypt.Net.BCrypt.HashPassword(plainOtp)` (`AuthService.cs:69`).
- The review branch (`AuthService.cs:78-84`) returns before the Development `[OTP]` line that prints `plainOtp` (`AuthService.cs:86-87`) and before `BuildOtpHtmlBody` / `BuildOtpTextBody` / `emailSender.SendAsync` (`AuthService.cs:95-101`). Its own Development console line prints the literal words "store review code", never the value. The `[AUTH] store review code issued` log carries only `UserId`.
- `RequestOtpAsync` returns `Task` (no value), so nothing reaches the HTTP response; the controller is not modified.
- The startup line (`Program.cs:562-565`) prints a boolean and a count only.
- Validation messages (`StoreReviewOptions.cs:55-82`) are constant strings; the only interpolation is the constant `MaxEmails`. `StoreReviewOptionsValidator` forwards that string unchanged, so `OptionsValidationException` at startup carries no value.
- No code path dumps configuration (no `GetDebugView`, no `Configuration.AsEnumerable`, no `GetChildren` in the solution) and no HTTP body logging is registered.
- An exception between line 66 and line 75 (for example from `SaveChangesAsync`) carries no reference to `plainOtp`.

Result: the code exists in memory, in the options instance and as a salted BCrypt hash in `AUTH_OTPS`, nowhere else.

### 2. Email comparison

- Both sides go through `EmailNormalizer.Normalize` (trim, then `ToLowerInvariant`): the configured entries in `NormalizedEmailSet()` (`StoreReviewOptions.cs:39-43`) and the request email, already normalized at `AuthService.cs:45` and normalized again (idempotent) in `IsReviewEmail` (`StoreReviewOptions.cs:50`).
- Spaces around entries and around the request email: removed (`TrimEntries` plus `Normalize`). Case: ignored on both sides. Empty entries (`a,,b`, trailing comma): dropped by `RemoveEmptyEntries` and the `Length > 0` guard. The empty request email can never match because the set never holds `""`. Duplicates: refused at startup after normalization (`StoreReviewOptions.cs:82-83`), so the set size equals the entry count.
- The set uses `StringComparer.Ordinal`, consistent with the already-lowered values.
- Disabled feature: `IsReviewEmail` short-circuits on `IsEnabled` (`StoreReviewOptions.cs:31`, `:50`), which is false when either setting is blank or the set is empty.

### 3. Validation (14ter.B)

| Rule | Where | Status |
|---|---|---|
| Both empty or absent = disabled, valid | `StoreReviewOptions.cs:55-56` | OK (whitespace-only counts as absent) |
| One setting without the other fails | `:57-60` | OK, both directions |
| Exactly 6 ASCII digits, 100000 to 999999 | `:63-64` | OK. ASCII range check (no Unicode digits), `int.Parse` is safe after it, leading zero refused |
| Not a repeated digit, not 123456, not 654321 | `:14-18`, `:65-66` | OK (000000 is already refused by the range) |
| Split on commas, trimmed, empty ignored, normalized | `:68-72` | OK, same pipeline as `NormalizedEmailSet` |
| 1 to 4 entries | `:73-74` | OK (`",,,"` alone fails here) |
| Exactly one @ with text on both sides | `:75-80` | OK |
| No duplicates after normalization | `:82-83` | OK |
| Messages contain no configured value | `:58-83` | OK |

`ValidateOnStart()` on its own would only fire at `app.Run` (host start, after the migrations). What really triggers validation before the migrations is the explicit `.Value` at `Program.cs:562`, which runs `OptionsFactory` and therefore the validator; it sits after `builder.Build()` (`Program.cs:528`) and well before `db.Database.MigrateAsync()` (`Program.cs:640`). This matches the pattern of `MemberInviteOptions` and `AuthRateLimitOptions`, and the P10 evidence (exit before migrations) confirms it.

### 4. Non-review accounts

`isReviewAccount` is false, so `plainOtp = GenerateOtp()` (`AuthService.cs:66`), the review branch is skipped and lines 86-101 are the previous code unchanged: `[OTP]` with the code only in Development, first name sanitising, subject, mail sent. Evidence P7 and P9 agree (mail delta 1).

### 5. Order of checks

Normalization (`:45`), user lookup with `UserIsEnabled` (`:48-52`) and `ResolveEffectiveIsCoach` (`:54`) run before the review decision (`:64-66`) and are unchanged. An unknown or disabled review email still gets the 400 "User not found or account is disabled."; a review email with an ambiguous role still gets the 409.

### 6. Attempts, expiry, invalidation, rate limit

The invalidation loop (`:57-61`) and the new row (`:67-74`) are shared by both paths. `VerifyOtpAsync`, `OtpMaxAttempts`, the controller and the `AppAuthOtp` limiter are not in the diff. Evidence P6 shows the 5-attempt limit applies to the review code.

### 7. Thread safety and allocation

`StoreReviewOptions` is immutable after binding (`init` setters, `static readonly` refused set, no mutable field). `IOptions<T>.Value` is a cached singleton. `NormalizedEmailSet()` builds a new `HashSet` on **every call**: parsing happens per call, not once. `IsReviewEmail` builds it twice per request when enabled (once inside `IsEnabled`, once for `Contains`), for review and non-review emails alike. When the feature is disabled, `IsEnabled` stops at the blank setting and nothing is allocated. No shared state, so it is thread safe; the cost (2 small sets of at most 4 strings per OTP request, behind a 30 per 15 minute limiter) is acceptable.

### 8. Public repository

No email, code, token or secret in the four files. The runtime evidence (out of scope) only names the local test addresses.

## Findings

### BLOCKER

None.

### SHOULD

None.

### BACKLOG

- **B1. Normalized set rebuilt on every call** (`StoreReviewOptions.cs:31`, `:34-46`, `:50`). Two allocations per OTP request when the feature is on. Thread safe and cheap, but a `Lazy<IReadOnlySet<string>>` or a set computed once in a post-configure step would remove the duplication and make `IsEnabled` a plain field read.
- **B2. The code is not trimmed** (`StoreReviewOptions.cs:62-63`). `HasCode` treats whitespace as absent, but a value with a stray space or a CR (a `.env` saved with CRLF line endings) fails the 6-digit rule and the API refuses to start. This is a safe, loud failure with a clear message, not a security issue; note it in the deployment runbook (save the VPS `.env` with LF) or trim the value before the checks.
- **B3. Inner whitespace accepted in email entries** (`StoreReviewOptions.cs:75-80`). An entry such as `review @example.com` passes validation and can never match a user, so the feature would be silently half enabled (`accounts=2` but one account unusable). Refusing any whitespace inside an entry would make a typo fail at startup.
- **B4. Response timing reveals a review account** (`AuthService.cs:78-84`). The review path skips the SMTP call, so it answers measurably faster than a normal account with an identical body. Low value to an attacker (the endpoint already distinguishes known and unknown emails, and brute force of the code is an accepted decision), but worth knowing.
- **B5. Misplaced comment and missing documentation** (`AuthService.cs:77`, `CLAUDE.md`). The "Lot 14.3: the login code is written to the console only in Development" comment now sits above the review block instead of the line it describes (`:86`). `CLAUDE.md` documents the email env vars but not `StoreReview__Emails` / `StoreReview__Code` and their startup refusals. No automated test project exists, so the 14ter rules are covered only by the runtime evidence.

## Deployment

Add to the **api-prod** service only (not api-demo), values read from the VPS `.env`:

```yaml
StoreReview__Emails: ${STORE_REVIEW_EMAILS}
StoreReview__Code: ${STORE_REVIEW_CODE}
```

Expected startup lines:

- api-prod: `[REVIEW] storeReview enabled=True accounts=2`
- api-demo: `[REVIEW] storeReview enabled=False accounts=0`

If api-prod refuses to start, the error line names the broken rule (never the value); fix the `.env` entry (see B2 for stray whitespace or CR).

Rollback: redeploy the previous image `mentora-api:lot14w3`. No migration in this lot, so no database step; the review accounts then simply receive a random code by mail again.

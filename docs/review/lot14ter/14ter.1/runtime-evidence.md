# Lot 14ter.1 runtime evidence: fixed login code for the store review accounts

Branch `feature/lot_14ter`, based on origin/main 45b530b (lot 14 merged). Local run, Development environment, Logging email provider. Only the local test addresses member@mentora.fr and coach@mentora.fr appear here. No code, no token, no mail line is recorded.

## Decisions

- 14ter.A: section `StoreReview` with two string settings, `Emails` (comma-separated) and `Code`. Both empty or absent means the feature is disabled (default; api-demo stays disabled).
- 14ter.B: startup validation through `IValidateOptions<StoreReviewOptions>`, same pattern as `MemberInviteOptionsValidator`. Messages name the rule and never a value. One setting without the other fails. Code is exactly 6 ASCII digits between 100000 and 999999 and is not one of 111111 to 999999 (repeated digit), 123456, 654321. Emails are split on commas, trimmed, empty entries ignored, normalized with `EmailNormalizer`; 1 to 4 entries, exactly one @ with text on both sides, no duplicates after normalization.
- 14ter.C: registration like `MemberInviteOptions` (`AddOptions().Bind().ValidateOnStart()` plus the validator singleton). Before the migrations, right after the `[AUTH]` block, one line: `[REVIEW] storeReview enabled={Enabled} accounts={Count}`.
- 14ter.D: `AuthService.RequestOtpAsync` injects `IOptions<StoreReviewOptions>`. User lookup and `ResolveEffectiveIsCoach` are unchanged. For a review email the configured code replaces `GenerateOtp()`, previous unused codes are still invalidated, the row keeps the BCrypt hash, the 10 minute expiry and the attempt counter, and the mail is not sent. It logs `[AUTH] store review code issued userId={UserId}`. In Development the console OTP line for a review account carries the words "store review code" instead of the code. Non-review accounts are unchanged. `VerifyOtpAsync` is not modified.
- 14ter.E: HTTP contract unchanged on `POST /api/v1/auth/otp/request` and `/api/v1/auth/otp/verify`.
- 14ter.F: the `AppAuthOtp` rate limit and the 5 attempts per code are unchanged.

## Files changed (4)

- new `Mentora.Core/Options/StoreReviewOptions.cs`
- new `Mentora.Infrastructure/Services/StoreReviewOptionsValidator.cs`
- `Mentora.API/Program.cs`
- `Mentora.Infrastructure/Services/AuthService.cs`

No appsettings file, no migration, no other file.

## Build

`dotnet build --no-incremental`: 0 errors, 19 warnings (same as main).

## Pre-check 8.0

Read-only SQL (`BEGIN READ ONLY ... ROLLBACK`): last row of `__EFMigrationsHistory` is `20261124234929_Lot14_9b_Notifications`. The newest migration file in the repo is the same one.

## Proofs

The review code was drawn in the PowerShell session with a cryptographic generator, kept in a variable and never printed. The review process ran with `AuthRateLimit__PermitLimit=300` (all proofs in one process would approach the default limit of 30). Test emails: member@mentora.fr is the review account, coach@mentora.fr is the non-review account.

| Proof | Result |
|---|---|
| P9 baseline, no StoreReview variable | `[REVIEW] storeReview enabled=False accounts=0`; otp/request for member@mentora.fr, isCoach false: 200; `[EMAIL] mode=` delta 1; body kept |
| P1 | `[REVIEW] storeReview enabled=True accounts=1` |
| P2 | otp/request for member@mentora.fr: 200; body identical to the P9 body |
| P3 | `[EMAIL] mode=` delta 0; `[AUTH] store review code issued` delta 1 |
| P4 | otp/verify with the review code: 200; accessToken present true; isCoach false |
| P5 | new request, wrong code: 400; review code: 200 (code stable across requests) |
| P6 | new request, 5 wrong verifications (400 x5), then review code: 400 (attempt limit applies); new request, review code: 200 |
| P7 | coach@mentora.fr, isCoach true: request 200; `[EMAIL] mode=` delta 1; review issued delta 0; verify with the review code: 400 |
| P8 | lines of the API logs containing the review code value: 0 |
| P10 | startup refusals below |

### P10 startup refusals

Each case is its own Development process. Every process exits with code -532462766 (0xE0434352, unhandled .NET exception at host start, before the migrations). The error line names the rule and contains no configured value (checked programmatically on the line and on the whole output).

| Case | Error line |
|---|---|
| Code without Emails | `StoreReview:Emails is required when StoreReview:Code is set.` |
| Emails without Code | `StoreReview:Code is required when StoreReview:Emails is set.` |
| Code 12345 | `StoreReview:Code must be exactly 6 ASCII digits between 100000 and 999999.` |
| Code 012345 | same rule as 12345 |
| Code 111111 | `StoreReview:Code is too easy to guess (repeated digit or straight sequence).` |
| Code 123456 | same rule as 111111 |
| Five emails | `StoreReview:Emails must hold between 1 and 4 entries.` |
| Same email twice, different case | `StoreReview:Emails must not contain duplicates.` |
| Email without @ | `StoreReview:Emails entries must each contain exactly one @ with text on both sides.` |

## Cleanup

API stopped (port 5243 free). Temp logs deleted (build, api stdout, api stderr: Test-Path False). The AUTH_OTPS and refresh token rows of coach@ and member@ are kept (accepted).

## Notes

- The review code draw uses a rejection-sampling generator because Windows PowerShell 5.1 has no `RandomNumberGenerator.GetInt32`; the range and the refused list are the same as in 14ter.B.

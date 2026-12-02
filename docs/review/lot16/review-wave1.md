# Lot 16 wave 1 review

Branch `feature/lot_16`, reviewed on 2026-12-02, read only session. Base `origin/main` at `8038733`.

## 1. Scope

Working tree: `git status --short` empty. Commits on top of `origin/main`:

| Commit | Title |
|---|---|
| `e215a5d` | docs(lot16): 16.0 read-only inventory |
| `ae615a3` | fix(lot16): 409 PROGRAM_TEMPLATE_NAME_TAKEN instead of 500 on duplicate program template name |
| `cb49443` | docs(lot16): 16.1 runtime evidence |

Files (`git diff --numstat origin/main...feature/lot_16`):

| File | Added | Removed |
|---|---|---|
| `Mentora.API/Controllers/Coach/CoachProgramTemplatesController.cs` | 2 | 0 |
| `Mentora.Infrastructure/Services/ProgramTemplateService.cs` | 42 | 2 |
| `docs/review/lot16/16.0/inventory.md` | 317 | 0 |
| `docs/review/lot16/16.1/runtime-evidence.md` | 204 | 0 |
| Total | 565 | 2 |

Code reviewed: 44 added and 2 removed lines in 2 files. No migration, no project or package file, no configuration file. The two docs files were read as context; every claim used below was checked against the code.

## 2. Findings

No BLOCKER, no SHOULD.

| Id | Severity | File:line | Description | Suggested fix |
|---|---|---|---|---|
| L16-R1 | BACKLOG | `Mentora.Infrastructure/Services/ProgramTemplateService.cs:165-168` | The safety net does not call `db.ChangeTracker.Clear()` before throwing, unlike the 16.0 proposal (inventory 4.9) and the existing patterns in AdminCoachService and AdminExerciseService. Harmless today: the context is scoped (`Mentora.API/Program.cs:163`), the exception leaves the service, the controller and the middleware, and nothing saves again in that request. It would matter only if a future caller caught the ConflictException and saved again on the same context (the failing INSERT would be retried). | Add `db.ChangeTracker.Clear();` in the catch block, for consistency with the other services. |
| L16-R2 | BACKLOG | `Mentora.API/Controllers/Coach/CoachProgramTemplatesController.cs:63-66, :83-89` | The XML summaries of Create and Update do not mention the 409 and `details.reason` `PROGRAM_TEMPLATE_NAME_TAKEN` (the 16.0 proposal planned a summary line, and CoachMembersController documents its reasons). Swagger shows a bare 409. | One sentence in each summary: "409 when the coach already has a template with this name (details.reason PROGRAM_TEMPLATE_NAME_TAKEN)". |
| L16-R3 | BACKLOG | `Mentora.Infrastructure/Services/ProgramTemplateService.cs:145-178` | No automated test covers the pre-check or the safety net (no program template test file exists, inventory 4.9 point 3). The behaviour is proven only by the manual runtime evidence P1 to P10. | Add integration tests when a test project for Lot 6 services exists. |

## 3. Answers to section 4

### 3.1 EnsureNameAvailableAsync

The predicate at `ProgramTemplateService.cs:148-150` is `ProgramTemplateCoachId == coachId && ProgramTemplateName == name && (currentId == null || ProgramTemplateId != currentId)`. `coachId` is a non null Guid, so a Mentora row (COACH_ID null) can never match: same result as the index, where `(coachId, name)` and `(NULL, name)` differ even with NULLS NOT DISTINCT (`Lot6_2_ProgramTemplates.cs:50-52`). There is no IsActive filter, matching the index, which covers soft deleted rows. The name is trimmed at the call sites (`:70`, `:104`) with the same `Trim()` used for the stored value (`:77`, `:107`), and the comparison is a plain SQL equality on the same column, so the pre-check accepts and refuses exactly what the index does (no case or accent folding). There is no global query filter on `ProgramTemplate` (`ProgramTemplateConfiguration.cs` has none), so soft deleted rows are visible to the query. On update, the current id is excluded (`:104`, `:150`), so a PUT keeping its own name passes. Order: Update loads the row by id and coach first and throws 404 (`:99-101`), then `ValidateAsync` (`:103`) throws 422, then the name check (`:104`) throws 409; Create runs 422 (`:69`) then 409 (`:70`). A null, empty or whitespace name is refused by `NotEmpty()` (`Mentora.Core/Validators/ProgramTemplate/ProgramTemplateRequestValidator.cs:12-14`) inside `ValidateAsync`, which throws before `request.Name.Trim()` is evaluated at `:70` or `:104`, so no NullReferenceException is reachable. The projection `Select(t => (bool?)t.ProgramTemplateIsActive)` returns a scalar, so nothing is tracked by the pre-check.

### 3.2 SaveOrThrowNameConflictAsync

`ProgramTemplateService.cs:159-169` wraps `SaveChangesAsync` with `catch (DbUpdateException ex) when (IsNameViolation(ex))`. `IsNameViolation` (`:175-178`) requires `InnerException is PostgresException`, `SqlState == PostgresErrorCodes.UniqueViolation` and `ConstraintName == "IX_PROGRAM_TEMPLATES_COACH_NAME"`, the exact name created by the migration (`Lot6_2_ProgramTemplates.cs:50`). Because the test is an exception filter, any other `DbUpdateException` (another constraint, a foreign key, a timeout) is not caught at all and propagates unchanged with its original stack, then becomes a 500 in the middleware (`GlobalExceptionMiddleware.cs:78-82`). Nothing is swallowed: the matching case always throws the 409. After a caught violation, the template stays in the Added (or Modified) state in the change tracker, but the context is not reused: the service is scoped (`Program.cs:351`), the DbContext is scoped (`Program.cs:163-164`), the exception leaves the request through the controller (`CoachProgramTemplatesController.cs:77`, `:102`, no catch) to the middleware, which only writes the response and never touches the DbContext. See L16-R1 for the missing `ChangeTracker.Clear()`, a consistency point only. The runtime evidence P9 shows the safety net firing (201 and 409, `existingIsActive` null).

### 3.3 Other write paths to PROGRAM_TEMPLATES

- `ProgramTemplateService.DeleteAsync` (`ProgramTemplateService.cs:119-129`): only sets IsActive and UpdatedDate, columns not in the index. Reachable (DELETE route), cannot violate the index.
- `ProgramTemplateSeeder.SeedAsync` (`Mentora.Infrastructure/Seeding/ProgramTemplateSeeder.cs:42-48`, `:84-102`): inserts Mentora rows (COACH_ID null) only after skipping every name already present among Mentora rows (exact comparison, same as the index). Runs at startup only, not reachable from HTTP. A 23505 would need two API instances seeding at the same time, not the deployment model.
- Migrations `Lot11_2_ProgramTreeFields.cs:44, :115`, `Lot11_7_RestFieldsJsonKeys.cs:24, :48`, `Lot14_9a_CircuitModes.cs:31, :80`: UPDATE the body column only, already applied, not reachable from HTTP.
- Read only, no write: `ProgramService.cs:76-80` (program created from a template copies the name into PROGRAMS, not into PROGRAM_TEMPLATES), `AdminExerciseService.cs:371, :394` (SELECT count and names).
- No other `db.ProgramTemplates.Add`, no `ExecuteUpdate` or raw INSERT or UPDATE on this table in `Mentora.Infrastructure/Services`, `Mentora.API` or `Mentora.Admin`. The controller has no duplicate route (`CoachProgramTemplatesController.cs:28-122`: GET, GET by id, POST, PUT, DELETE).

Conclusion: the only HTTP paths that can hit the index are Create (`:88`) and Update (`:114`), both now protected.

### 3.4 Contract

The only response change is the new 409 on POST and PUT. The success responses are built exactly as before: `ToResponse` (`ProgramTemplateService.cs:210-221`) and `ToHeaderResponse` (`:198-208`) are untouched by the diff, and the controller envelopes (`CoachProgramTemplatesController.cs:42`, `:60`, `:78-80`, `:103`) are unchanged. The controller diff adds two `[ProducesResponseType(StatusCodes.Status409Conflict)]` lines (`:72`, `:96`) and nothing else. No DTO, route, verb or query parameter changed. The runtime evidence P10 matches this (same keys in the same order before and after).

### 3.5 GlobalExceptionMiddleware path

`ConflictException` stores `Details` (`Mentora.Core/Exceptions/ConflictException.cs:3-5`). `NameTaken` builds it with an English message and `details = new { reason = "PROGRAM_TEMPLATE_NAME_TAKEN", existingIsActive }` (`ProgramTemplateService.cs:171-173`). The middleware catches it at `GlobalExceptionMiddleware.cs:29-33`, logs a warning (not an error) and calls `WriteResponseAsync(context, 409, ex.Message, ex.Details)`. Since `details` is a non null anonymous object (even when `existingIsActive` is null), the branch at `:90-99` writes `{ success: false, data: null, error, details, statusCode: 409 }`. The middleware is registered at `Program.cs:662`. Matches the bodies of P1, P2 and P9 in the runtime evidence.

### 3.6 Public repository hygiene

Counts on the whole diff `origin/main...feature/lot_16`: JWT pattern 0, OTP marker pattern 0, private key header pattern 0, Google service account pattern 0, gmail address pattern 0, web2success address pattern 0, mentorapp address pattern 0, the two PROD team fixture id prefixes 0 each. Configuration files touched (appsettings, .env, docker-compose, nginx, .gitattributes, .dockerignore, .gitignore): none. Migrations touched: none. The runtime evidence masks ids as `<id>` and the second coach address as `<coach2-email>`.

### 3.7 Dashes

Added lines of the diff: 565. Em dash (U+2014): 0. En dash (U+2013): 0. The count was taken with UTF-8 decoding, checked by a sanity count of 28 `é` characters in the same added lines.

## 4. Accepted decisions

- Decision A (30/11): 409 on POST and PUT /api/v1/coach/program-templates for another template of the same coach with exactly the same trimmed name, active or soft deleted; Mentora names never conflict; PUT keeping its own name never conflicts; no migration, no index change.
- Conflict shape: English sentence in `error`, `details { reason "PROGRAM_TEMPLATE_NAME_TAKEN", existingIsActive bool, or null in the safety net }`.
- Single FirstOrDefaultAsync projection instead of AnyAsync.
- Two EF Core "fail:" log lines on a handled unique violation (documented in P9).
- Q3 proved on a coach session template locally; re-run on api-demo planned.

## 5. Deployment

The runbook section "Lot 16 (01/12)" must contain:

1. Nature of the change: code only. No migration, no new environment variable, no docker-compose change, no nginx change.
2. Build and tag the image `mentora-api:lot16`. Keep the previous image tag noted for rollback.
3. Backups before any restart: dump of both databases (demo and prod) and copy of both audio folders, with their sizes checked.
4. Order: api-demo first, api-prod only after the api-demo checks pass.
5. Checks after each start:
   - no "Applying migration" line in the startup log;
   - the usual startup lines (seeders, listening, health route 200);
   - zero `fail:` and zero `crit:` lines at startup (count only).
6. Functional check on api-demo only, with a coach session:
   - POST /api/v1/coach/program-templates with a fixed fixture name (for example `l16-deploy-check`): 201, note the returned id;
   - same POST again: 409 with `details.reason` `PROGRAM_TEMPLATE_NAME_TAKEN` and `existingIsActive` true;
   - note: this second POST is caught by the pre-check, so it must not add any `fail:` line.
7. Q3 re-run on api-demo: first a read only count, `SELECT count(*) FROM "SESSION_TEMPLATES" WHERE "COACH_ID" IS NULL;`. If greater than 0, GET /api/v1/coach/session-templates/{id} on one platform template and count the `id` keys inside `sessionNode` (expected 0). If 0, record that no platform template exists and Q3 stays proven on a coach template only.
8. Cleanup on api-demo by fixed ids noted in step 6: a SQL script deleting the fixture row(s) from "PROGRAM_TEMPLATES" by "PROGRAM_TEMPLATE_ID", run first inside `BEGIN; ... ROLLBACK;` with the row count checked, then the same script with `COMMIT;`.
9. Rollback: restart on the previous image tag. No migration Down (there is no migration in this lot).

## 6. Verdict

Ready to deploy: **yes**. No BLOCKER and no SHOULD; the three BACKLOG items do not affect behaviour in production.

# Lot 16, step 16.0: read-only inventory

Branch `feature/lot_16`, HEAD `8038733`. Read only: no build, no run, no commit. Every finding carries file:line from this branch.
Note: some source strings contain an em dash character; in this file it is written `U+2014` to respect the no-dash rule.

## 2. Preflight

| Check | Output | Expected | OK |
|---|---|---|---|
| 2.1 `git branch --show-current` | `feature/lot_16` | feature/lot_16 | yes |
| 2.2 `git log --oneline -1` | `8038733 docs(lot14ter): wave 1 review report and VPS evidence` | 8038733 | yes |
| 2.3 `git status --short` | (empty) | empty | yes |

2.4 Last 5 migrations in `Mentora.Infrastructure/Persistence/Migrations` (Designer and ModelSnapshot excluded):

```
20261119221223_Lot14_1_UserEmailCi.cs
20261120193442_Lot14_2_OtpAttempts.cs
20261123042911_Lot14_8_CoachCreatedAudit.cs
20261124221921_Lot14_9a_CircuitModes.cs
20261124234929_Lot14_9b_Notifications.cs
```

The last one is `20261124234929_Lot14_9b_Notifications`. `git show --stat 0dbfbf3 09d1686 8038733` filtered on "Migrations": no line. Lot 14 ter added no migration.

## 3. Point 1: coachId on program templates

### 3.1 CoachProgramTemplatesController

Class level: route `api/v1/coach/program-templates` (`Mentora.API/Controllers/Coach/CoachProgramTemplatesController.cs:10`), policy `CoachOnly` (:11), Swagger group `coach` (:12), tag `Coach U+2014 Program templates` (:13). Every action reads `coachId` from the claim (:40, :58, :75, :99, :117).

| Action | Verb and route | Service call | Declared codes |
|---|---|---|---|
| GetAll (:33) | GET `/` (:28), query `search`, `goal`, `scope` = ALL default, `includeInactive` = false (:34-37) | ListForCoachAsync (:41) | 200, 400, 401, 403 (:29-32) |
| GetById (:56) | GET `/{programTemplateId:guid}` (:51) | GetByIdForCoachAsync (:59) | 200, 401, 403, 404 (:52-55) |
| Create (:73) | POST `/` (:67) | CreateAsync (:76), 201 with Location (:77-79) | 201, 400, 401, 403, 422 (:68-72). **No 409 declared.** |
| Update (:96) | PUT `/{programTemplateId:guid}` (:89) | UpdateAsync (:100) | 200, 400, 401, 403, 404, 422 (:90-95). **No 409 declared.** |
| Delete (:115) | DELETE `/{programTemplateId:guid}` (:110) | DeleteAsync (:118), 204 | 204, 401, 403, 404 (:111-114) |

### 3.2 Response DTOs

- `ProgramTemplateHeaderResponse` (`Mentora.Core/DTOs/ProgramTemplate/ProgramTemplateHeaderResponse.cs:16-26`): `CoachId` is the **2nd** parameter, type `Guid?` (:18), documented "Owning coach, or null when this is a shared Mentora template" (:8).
- `ProgramTemplateResponse` (`Mentora.Core/DTOs/ProgramTemplate/ProgramTemplateResponse.cs:16-27`): `CoachId` is the **2nd** parameter, type `Guid?` (:18), same doc (:7).
- JSON options: `Mentora.API/Program.cs:479-485` adds a `JsonStringEnumConverter`; grep for `DefaultIgnoreCondition` in `Mentora.API/**/*.cs`: not found. So nulls are serialised: `coachId` is always present on the wire, `null` for a Mentora template.

### 3.3 ProgramTemplateService list and get

`Mentora.Infrastructure/Services/ProgramTemplateService.cs`:
- `ListForCoachAsync` (:24-52): scope validated (:27, :140-144, 400 on anything other than `ALL`, `MENTORA`, `MINE`, case sensitive). Base filter `CoachId == null || CoachId == coachId` (:30-31). `MENTORA` adds `CoachId == null` (:33-34); `MINE` adds `CoachId == coachId` (:35-36). Inactive rows excluded unless `includeInactive` (:38-39). Search with `ILike` (:41-42). Ordered by name (:49), projected with `ToHeaderResponse` (:50).
- `GetByIdForCoachAsync` (:54-63): same visibility predicate (:58-59), **no IsActive filter** (an inactive own or Mentora template is still readable), 404 otherwise (:60), mapped by `ToResponse` (:62).
- Mapping: `ToHeaderResponse` passes `t.ProgramTemplateCoachId` as 2nd argument (:158-160); `ToResponse` the same (:170-172).

### 3.4 ProgramTemplateSeeder

`Mentora.Infrastructure/Seeding/ProgramTemplateSeeder.cs`:
- 2 Mentora templates (:27-35): `Prise de masse U+2014 débutant` (MuscleGain, 4 weeks, :29-31) and `Remise en forme U+2014 débutant` (GeneralFitness, 4 weeks, :32-34).
- Idempotence by name among `CoachId == null` rows (:42-50).
- Inserted with `ProgramTemplateCoachId = null` (:86), `IsActive = true` (:92).
- A template whose exercise is missing is skipped with a warning (:76-81).

### 3.5 Conclusion (from code, no runtime)

| Field | Coach template | Mentora template |
|---|---|---|
| programTemplateId | row id | row id |
| **coachId** | the coach's CoachId (Guid) | **null** (present, not omitted) |
| name, description, goal (wire value), durationWeeks | row values | row values |
| body (GET by id only) | block tree | block tree |
| isActive, createdDate, updatedDate | row values | row values |

The field PJ needs to tell "mine" from "Mentora" already exists on both the list and the detail. Nothing to change server side for point 1, unless the app reads another name (for example `isPlatform`, which exists only on session templates, see 5.2).

## 4. Point 2: duplicate template name returns 500

### 4.1 The index

`Mentora.Infrastructure/Persistence/Migrations/20260811132427_Lot6_2_ProgramTemplates.cs:48-53`:

```sql
CREATE UNIQUE INDEX "IX_PROGRAM_TEMPLATES_COACH_NAME"
  ON "PROGRAM_TEMPLATES" ("PROGRAM_TEMPLATE_COACH_ID", "PROGRAM_TEMPLATE_NAME")
  NULLS NOT DISTINCT;
```

- Columns: `PROGRAM_TEMPLATE_COACH_ID`, `PROGRAM_TEMPLATE_NAME`.
- `NULLS NOT DISTINCT`: yes (two Mentora templates cannot share a name, comment :45-47).
- Filter on IS_ACTIVE: **none** (no WHERE clause). A deactivated row still holds its name.
- Case: `PROGRAM_TEMPLATE_NAME` is `character varying(120)` (:20), no citext, no lower(): **case sensitive and exact** (accents too).
- The EF configuration does not declare this index, on purpose (`Mentora.Infrastructure/Persistence/Configurations/ProgramTemplateConfiguration.cs:67-70`).

### 4.2 Later migrations

Grep `IX_PROGRAM_TEMPLATES_COACH_NAME` across the repo: only the Lot6_2 file (:50). Grep `PROGRAM_TEMPLATE_NAME` in migrations (Designer excluded): only Lot6_2 (:20, :51) and the snapshot (:2549). Later migrations touching `PROGRAM_TEMPLATES` only UPDATE the body (Lot11_2 :44, :115; Lot11_7 :24, :48; Lot14_9a :31, :80). The index is unchanged since Lot 6.2.

### 4.3 Paths that hit the index

`Mentora.Infrastructure/Services/ProgramTemplateService.cs`. None of Create, Update or Delete has a pre-check or a catch.

| # | Scenario | Code path | Result today |
|---|---|---|---|
| a | POST with a name already used by an **active** template of the same coach | CreateAsync, name trimmed (:75), `SaveChangesAsync` (:86) | 23505 on IX_PROGRAM_TEMPLATES_COACH_NAME, **500** |
| b | POST with the name of a template the coach **deleted** | DeleteAsync only sets `IsActive = false` (:122), row stays; index has no IS_ACTIVE filter (4.1) | **500**. Worse: the deleted template is hidden from the default list (:38-39), so the coach cannot see what blocks the name |
| c | PUT renaming to a name used by another template of the same coach (active or deleted) | UpdateAsync, name trimmed (:104), save (:111) | **500** |
| c' | PUT keeping its own name | same row, same key | no violation, 200 |
| d | Names differing only by surrounding spaces (`"Foo "` vs `"Foo"`) | trim at :75 and :104 makes them equal | **500** |
| e | Names differing only by case (`"foo"` vs `"Foo"`) | exact varchar comparison | **no violation**, both rows accepted (201) |
| f | Coach creates a template with the same name as a Mentora template | key (coachId, name) vs (NULL, name): NULLS NOT DISTINCT only makes NULL equal NULL | **no violation**, 201 |
| g | PUT on a deleted template of the coach | FindOwned predicate has no IsActive filter (:97-99) | allowed, and can also hit the index like c |
| h | DeleteAsync | only updates IsActive and UpdatedDate (:122-125) | never hits the index |

Validation runs before the save (:68, :101) and does not look at names (4.4), so the body is fully valid when the 500 occurs.

### 4.4 Validators

- `Mentora.Core/Validators/ProgramTemplate/ProgramTemplateRequestValidator.cs:12-14`: Name `NotEmpty`, `MaximumLength(120)`. No uniqueness rule.
- `Mentora.Core/Validators/ProgramTemplate/ProgramTemplateBodyValidator.cs`: body tree only (blocks, sessions, circuits, exercise visibility, :42-219). No template name rule.
Search: grep `Unique|AnyAsync|Name ==` in both files: not found.

### 4.5 GlobalExceptionMiddleware today

`Mentora.API/Middleware/GlobalExceptionMiddleware.cs`: catches NotFound (:14), Unauthorized (:19), Forbidden (:24), Conflict (:29-33), ValidationException (:34-56), Mux/Audio (:57-72), `InvalidOperationException` (:73-77). `DbUpdateException` derives from `DataException`, not from `InvalidOperationException`, so it falls into `catch (Exception)` (:78-82): `LogError("Unhandled exception")` and **500** `{ success: false, data: null, error: "An unexpected error occurred.", statusCode: 500 }`. Confirmed: a 23505 on the template index is a 500.

### 4.6 Existing 409 patterns

| Where | Pre-check | Catch filter | ConflictException arguments | JSON |
|---|---|---|---|---|
| AdminExerciseService create, `Mentora.Infrastructure/Services/AdminExerciseService.cs:478-483` | `EnsureNameFreeAsync` (:636-653): folded key (accents, case, spaces ignored) among Mentora rows, excluding self | `IsNameViolation` (:655-658): `PostgresException`, `SqlState == UniqueViolation`, `ConstraintName` in (`UX_EXERCISES_MENTORA_NAME_CI`, `IX_EXERCISES_COACH_NAME`) | in catch: `ChangeTracker.Clear()` (:480), re-run `EnsureNameFreeAsync` to get details (:481), else `new ConflictException("EXERCISE_NAME_TAKEN")` (:482) | `error: "EXERCISE_NAME_TAKEN"`, details `{ exerciseId, sourceCode, name }` when the re-check finds the row, no details otherwise |
| AdminExerciseService update (:505, :547-556) | `EnsureNameFreeAsync(name, exercise.ExerciseId)` before writes (:505) | same `IsNameViolation` (:551) | same as create (:553-555) | same |
| AdminExerciseService `EnsureNameFreeAsync` throw (:647-652) | n/a | n/a | `("EXERCISE_NAME_TAKEN", new { exerciseId, sourceCode, name })` | `error: "EXERCISE_NAME_TAKEN"`, `details: { exerciseId, sourceCode, name }` |
| AdminCoachService create, `Mentora.Infrastructure/Services/AdminCoachService.cs:98-114, 183-188, 248-251` | advisory lock `UserEmailLock.Sql` first statement of the tx (:98), then lower(email) query (:102-114) | `IsEmailViolation` (:248-251): UniqueViolation and `ConstraintName` in (`UX_USERS_EMAIL_CI`, `IX_USERS_USER_EMAIL`) | pre-check: `("EMAIL_TAKEN", new { existingAccount, isEnabled })` (:113); catch: `ChangeTracker.Clear()` (:186), `("EMAIL_TAKEN", new { existingAccount = null, isEnabled = null })` (:187) | `error: "EMAIL_TAKEN"`, `details: { existingAccount, isEnabled }` |
| ConversationService, `Mentora.Infrastructure/Services/ConversationService.cs:471-477` and `:531-...` | read before insert (:452-455, :482-516) | `PostgresException pg && pg.SqlState == "23505"`, **no constraint name** | no ConflictException: race recovery, `ChangeTracker.Clear()` then re-read the winner row | 200/201 with the existing conversation |
| UserDeviceService, `Mentora.Infrastructure/Services/UserDeviceService.cs:40-46` | read by token (:21-22) | `SqlState == "23505"`, no constraint name | no ConflictException: race recovery, re-read then update or reassign (:49-64) | 200 |

Note: the admin routes put the code in `error` (message = code). ConversationService and UserDeviceService are race recoveries, not 409s.

### 4.7 App-side 409 convention

- `ConflictException(string message, object? details = null)` stores `Details` (`Mentora.Core/Exceptions/ConflictException.cs:3-5`).
- Middleware: 409 with `error = ex.Message` and `details = ex.Details` (`GlobalExceptionMiddleware.cs:29-33`), envelope `{ success: false, data: null, error, details, statusCode }` when details is not null (:90-99), without `details` otherwise (:103-109).
- Lot 14.1 POST `/api/v1/coach/members` (`Mentora.API/Controllers/Coach/CoachMembersController.cs:12, :26`) documents "Conflicts carry details.reason" (:21). Service helper `Conflict(reason, message) => new(message, new { reason })` (`Mentora.Infrastructure/Services/CoachMemberInviteService.cs:177-178`), used at :97, :99, :101, :109. Example: `error: "This member is already attached to this coach."`, `details: { reason: "ALREADY_ATTACHED" }`.
- Same shape on the program routes the app already uses: `PROGRAM_NOT_EDITABLE` (`ProgramService.cs:177-179`), `PROGRAM_HAS_HISTORY` (:309-316), `PROGRAM_SESSION_TYPE_INCOMPATIBLE` (:326-328), and the quiz routes (`QuizBasicService.cs:158, :162`).
- Rule for mobile routes: **code in `details.reason`, human English message in `error`**.

### 4.8 PJ's duplicate with " (copie)"

The program template controller has no duplicate route (3.1); the app sends POST `/coach/program-templates` with name `<original> (copie)`. Mentora `Prise de masse U+2014 débutant` duplicated by coach X:
1. First POST: key (X, `Prise de masse U+2014 débutant (copie)`): free, 201.
2. Second POST of the same duplicate: same key, scenario 4.3 a (or b if the first copy was deleted): **23505, 500**.
The original Mentora name never collides with the copy (4.3 f), only the second copy collides with the first.

### 4.9 Proposal (not implemented)

Smallest change giving 409 on every path a, b, c, d, g of 4.3:

1. **Both pre-check and catch**, like AdminExerciseService.
   - Pre-check in CreateAsync (before :85) and UpdateAsync (before :111): `db.ProgramTemplates.AsNoTracking().Where(t => t.ProgramTemplateCoachId == coachId && t.ProgramTemplateName == trimmedName && t.ProgramTemplateId != selfId)` with **no IsActive filter** (the index has none). Exact comparison, same as the index, so the pre-check never refuses what the index would accept.
   - Catch `DbUpdateException` when `PostgresException { SqlState: UniqueViolation, ConstraintName: "IX_PROGRAM_TEMPLATES_COACH_NAME" }` around both saves (race between two POSTs). Matching the constraint name keeps any other unique violation as a 500 instead of mislabelling it. In the catch: `ChangeTracker.Clear()` then throw the same 409.
   - No transaction needed: the catch is the race guard; the pre-check only gives details.
2. Code and message, mobile convention (4.7): `new ConflictException("A program template with this name already exists.", new { reason = "PROGRAM_TEMPLATE_NAME_TAKEN", programTemplateId = hit.ProgramTemplateId, isActive = hit.ProgramTemplateIsActive })`. `isActive = false` tells the app the name is held by a deleted template (case b). In the catch, details carry only `reason` (as AdminCoachService :187).
3. Files that would change:
   - `Mentora.Infrastructure/Services/ProgramTemplateService.cs` (pre-check helper, two try/catch, `using Npgsql`).
   - `Mentora.API/Controllers/Coach/CoachProgramTemplatesController.cs` (`ProducesResponseType(409)` on Create and Update, summary line "409 details.reason PROGRAM_TEMPLATE_NAME_TAKEN").
   - Tests: no existing test file found (glob `**/*ProgramTemplate*Tests*.cs`: none; grep `program-templates` outside docs: only the controller). Runtime proof would go in docs/review/lot16.
   - No migration, unless question 10.1 picks option B.

## 5. Point 3: sessionNode on session templates

### 5.1 CoachSessionTemplatesController

Route `api/v1/coach/session-templates`, `CoachOnly`, group `coach` (`Mentora.API/Controllers/Coach/CoachSessionTemplatesController.cs:14-16`).

| Action | Route | Codes |
|---|---|---|
| GetAll (:36) | GET `/` scope mine/platform/all, nature, sessionType, search, limit 1..100, cursor (:31, :37-42) | 200, 400, 401, 403 (:32-35) |
| GetById (:61) | GET `/{id:guid}` (:56) | 200, 401, 403, 404 (:57-60) |
| Create (:80) | POST `/` (:74) | 201, 400, 401, 403, 422 (:75-79) |
| Update (:102) | PUT `/{id:guid}` (:95) | 200, 400, 401, 403, 404, 422 (:96-101) |
| Delete (:120) | DELETE `/{id:guid}` (:115), physical delete | 204, 401, 403, 404 (:116-119) |
| Duplicate (:138) | POST `/{id:guid}/duplicate` (:133) | 201, 401, 403, 404 (:134-137) |

### 5.2 DTOs

`Mentora.Core/DTOs/SessionTemplate/SessionTemplateResponses.cs`:
- `SessionTemplateResponse` (:28-41): `SessionNode` is the **last (13th)** parameter, type `ProgramTemplateSession` (:41), after `Circuits` (:40).
- `SessionTemplateItemResponse` (:6-17): no `SessionNode`, no `Circuits` (counts only). Confirmed absent from the list.
- Both carry `IsPlatform` (:12, :34), computed as `CoachId is null` (`SessionTemplateService.cs:297, :329`); no `coachId` field on session templates.

### 5.3 How SessionNode is built

`Mentora.Infrastructure/Services/SessionTemplateService.cs:305-337`:
- Circuits deserialised from `SESSION_TEMPLATE_CONTENT` (:307, :282-283).
- Node (:313-321): `Name` = template name, `Type` = session type, `Nature` = template nature, `DayOfWeek = 1`, `Position = 1`, `Circuits` = the same circuit list.
- Ids: `ProgramTemplateSession` has no `Id` property (`Mentora.Core/DTOs/ProgramTemplate/Body/ProgramTemplateSession.cs:3-21`), nor `ProgramTemplateCircuit` (`ProgramTemplateCircuit.cs:9-30`), nor `ProgramTemplateExercise` (`ProgramTemplateExercise.cs:3-26`, only `exerciseId`, the catalog id). So `id` and `sessionId` are **absent** from the JSON (not null) at session, circuit and exercise level.
- dayOfWeek 1 and position 1 are placeholders for the app (comment :310-312, DTO doc :23-27).

### 5.4 Duplicate route

`DuplicateAsync` (:186-209): source must be visible (own, or active platform) (:188, :213-218); copy owned by the caller, `SourceCode = null`, name `CopyName` (:195) = original + `" (copie)"`, base cut so total stays within 100 chars, never splitting a surrogate pair (:241-254); content copied as is (:199). Response = `ToResponse(copy)` (:208), so the full `SessionTemplateResponse` with `sessionNode`, 201 with Location (controller :142-144).

### 5.5 Unique indexes on SESSION_TEMPLATES

`Mentora.Infrastructure/Persistence/Migrations/20261006065717_Lot11_5_SessionTemplates.cs`: PK (:32), non unique `IX_SESSION_TEMPLATES_COACH_ID` (:41-44), checks (:46-65), and the only unique index `UX_SESSION_TEMPLATES_SOURCE_CODE` on SOURCE_CODE `WHERE COACH_ID IS NULL` (:67-71). Coach rows always have SOURCE_CODE null (check :47-49, Create :138, Duplicate :194). Grep `SESSION_TEMPLATES` in later migrations: only UPDATE of content (Lot11_7, Lot14_9a). **No name index: duplicates and repeated "(copie)" never 500 on session templates.**

## 6. Point 4: PUT training-programs inserts id-less nodes

### 6.1 Route and DTOs

- `PUT api/v1/coach/training-programs/{programId:guid}` (`Mentora.API/Controllers/Coach/CoachProgramsController.cs:16, :97`), `CoachOnly` (:17), codes 200, 400, 401, 403, 404, 409, 422 (:98-104), doc of the id rules (:79-96). Calls `ProgramService.UpdateAsync` (:108).
- `Guid? Id` declared on: `UpdateProgramBlock.cs:9`, `UpdateProgramSession.cs:11` ("null inserts a new session", :7-10), `UpdateProgramCircuit.cs:8`, `UpdateProgramExercise.cs:11` ("null inserts a new exercise", :7-10). `UpdateProgramBody` (`UpdateProgramBody.cs:10-23`) has no id; doc :5-9 states "a node without id is inserted".

### 6.2 Validators

- `UpdateProgramRequestValidator` (`Mentora.Core/Validators/Program/UpdateProgramRequestValidator.cs`): Name, Goal, DurationWeeks, Body not null (:12-25); the tree is validated **without ids** through `Body.ToTemplateBody()` and the shared `ProgramTemplateBodyValidator` (:38-40). No id rule here.
- `UpdateProgramNodeIdsValidator` (`Mentora.Core/Validators/Program/UpdateProgramNodeIdsValidator.cs`): only nodes **with** an id are collected (:64, :75, :84, :89). Rules: duplicate id, "appears more than once" (:44-45); unknown, other program or wrong kind, same message "is not a {kind} of this program" (:46-47, doc :19-21). Null entries skipped (:60-61, :71-72, :80-81, :89 `exercise?.Id`). A node without id is never an error.

### 6.3 Insert path

`Mentora.Infrastructure/Services/ProgramService.cs`:
- `PlanTree` (:460-492): `blockId = b.Id ?? Guid.NewGuid()` (:464), `sessionId = s.Id ?? Guid.NewGuid()` (:470), `circuitId = c.Id ?? Guid.NewGuid()` (:476), `exerciseId = e.Id ?? Guid.NewGuid()` (:482); each child is planned under its parent's (existing or new) id.
- Writes: an id not in the existing maps is added: block (:341-347), session as `Planned`, no booking link (:356-370), circuit (:388-394), exercise (:405-411).
- So a new session without id in an existing block, with circuits and exercises without id, is fully inserted. A new circuit or exercise without id inside an **existing** session (session keeps its id) is also inserted (:476/:482 then :390-393/:407-410), parent = the existing session/circuit id.
- One transaction Serializable (:188), one SaveChanges (:432), commit (:433).

### 6.4 What can still refuse such a body

| Check | Where | Status |
|---|---|---|
| Ownership | `ProgramService.cs:171-173` | 404 |
| Archived or completed program | :176-179 | 409 `PROGRAM_NOT_EDITABLE` |
| Tree rules (levels, positions contiguous from 1, dayOfWeek 1..7, session type, circuit modes, exercise visibility) | :181-186 via `ProgramTemplateBodyValidator.cs:94, :169, :179-182, :201-202, :74-78` | 422. The sessionNode placeholders (position 1) must be re-numbered by the app when the session is not the first of its block |
| Unknown or duplicated id | :199-208 | 422 |
| Existing node with history deleted, moved, or exercise swapped | :240-316 | 409 `PROGRAM_HAS_HISTORY`. A pure insertion does not trigger it, unless the same body also drops or moves a node with history |
| Kept booked session with incompatible type | :318-328 | 409 `PROGRAM_SESSION_TYPE_INCOMPATIBLE` (kept sessions only, never a new one) |

Conclusion: from the code, a body that adds a session copied from `sessionNode` (no ids) is accepted, provided position and dayOfWeek are valid and the rest of the existing tree is sent back with its ids.

## 7. Voice messages of 27/11 (for a later read-only SQL)

### 7.1 Tables and columns

`Mentora.Infrastructure/Persistence/Configurations/MessageConfiguration.cs`, table `MESSAGES` (:13):

| Field | Column | Line |
|---|---|---|
| message id | `MESSAGE_ID` | :17 |
| conversation id | `CONVERSATION_ID` | :21 |
| sender type | `MESSAGE_SENDER_TYPE` (`MEMBER` / `COACH`) | :36 |
| sender id | `MESSAGE_SENDER_ID` | :42 |
| sent date | `MESSAGE_SENT_DATE` (timestamptz, UTC) | :51 |
| type | `MESSAGE_TYPE` (`TEXT` / `AUDIO`) | :64 |
| audio path | `MESSAGE_AUDIO_PATH` (varchar 200) | :78 |
| content type | `MESSAGE_AUDIO_CONTENT_TYPE` (varchar 20) | :82 |
| duration | `MESSAGE_AUDIO_DURATION_MS` | :86 |
| size | `MESSAGE_AUDIO_SIZE_BYTES` | :89 |
| waveform | `MESSAGE_AUDIO_WAVEFORM` (jsonb int array) | :93 |

Conversation side (`ConversationConfiguration.cs`): table `CONVERSATIONS` (:11), `CONVERSATION_ID` (:15), `MEMBER_ID` (:19), `COACH_ID` (:23). Values written at `ConversationService.cs:197-213`: content `""`, type Audio, size = bytes copied from the upload (:178, :211), duration and waveform from the analysis (:210, :212).

### 7.2 Waveform and duration

`Mentora.Infrastructure/Services/Audio/FfmpegVoiceAudioProcessor.cs`:
- Decode to mono 8 kHz s16le PCM, capped at `MaxDurationMs/1000 + 1` = 121 s (:31, :119-124; `VoiceMessageRules.cs:16` MaxDurationMs = 120 000).
- Duration = PCM sample count / 8000, in ms (:133-134). It is the **decoded audio length**, silence included. Min 300 ms (:135, `VoiceMessageRules.cs:13`), max 120 s (:137).
- Waveform (:220-251): 48 contiguous slices of equal sample count (`WaveformBars = 48`, `VoiceMessageRules.cs:19`), RMS per slice, value = round(rms / max_rms x 100), clamped 0..100 (`WaveformMax = 100`, :22). Normalised to the loudest slice: at least one bar is 100 unless the file is pure silence (all 0).

Reading the columns:
- **File that keeps recording silence after 35 s** (say 60 s in total): `MESSAGE_AUDIO_DURATION_MS` close to 60 000; each bar covers 1.25 s, so bars 0 to about 27 carry the voice (values up to 100) and bars about 28 to 47 are near 0 (only background noise). Size grows with the full length.
- **File cut at 35 s**: `MESSAGE_AUDIO_DURATION_MS` close to 35 000; each bar covers about 0.73 s; voice spread over all 48 bars, no flat tail near 0 at the end (unless the speaker paused).
- So: long duration plus a flat tail of the waveform means the recorder kept running; duration about 35 000 means the file itself stops at 35 s. Where the player stops in the app is not visible in these columns.

## 8. Notifications for the privacy page (facts only)

### 8.1 Devices

- Entity `UserDevice` (`Mentora.Core/Entities/UserDevice.cs:11-21`), table `USER_DEVICES` (`UserDeviceConfiguration.cs:13`): `USER_DEVICE_ID` (:17), `USER_DEVICE_TOKEN` varchar 512, unique (:21-25), `USER_DEVICE_PLATFORM` `IOS` / `ANDROID` (:34, :57-69), `USER_DEVICE_CREATED_DATE` (:40), `USER_DEVICE_LAST_SEEN_DATE` (:44), `USER_ID` (:48), cascade delete with the user (:51-54). No model, OS version, IP or app version stored.
- `POST /api/v1/devices` (`Mentora.API/Controllers/Auth/UserDevicesController.cs:11, :24-30`), any authenticated user (:12), body `{ token, platform }` (`Mentora.Core/DTOs/Device/RegisterDeviceRequest.cs:5`). Service (`UserDeviceService.cs:16-65`): insert with created = last seen = now (:26-33); same owner: last seen updated (:49-53); another owner: row reassigned, dates reset (:54-62).
- `DELETE /api/v1/devices` body `{ token }` (controller :37-43), deletes only the caller's row (`UserDeviceService.cs:67-74`).

### 8.2 What is sent to Google and when a device is deleted

- Payload (`Mentora.Infrastructure/Services/Push/FcmClient.cs:193-204`): `message.token`, `notification { title, body }`, `data`, android priority HIGH and sound default, apns sound default. Sent to `fcm.googleapis.com/v1/projects/{projectId}/messages:send` (:162-163).
- Data keys (`NotificationComposer.cs:153-159` plus `PushNotificationSender.cs:228-240`): `type`, then by type `memberId` or `coachId` (chat, :38, :46), `sessionId` and `memberId` (booking and cancel for coach, :60, :85), `sessionId` (for member, :72, :97), `memberId` (member joined, :112), plus `notificationId` added at send time (:238). Ids only, no text in data.
- Title and body (`Mentora.Core/Notifications/NotificationTexts.cs`): chat title = sender full name (:44, composer :37, :45); chat body = message text collapsed to one line and **cut at 120 chars with "..."** (:15, :47-60); voice message body = `Message vocal` (:16, :49-50; `ConversationService.cs:226`). Bookings, cancellations, member joined: fixed French texts with first name or full name and date (:62-75). All titles cut at 100, bodies at 200 (:13-14, :78-87; composer :141-142). So **the start of each chat text message is sent to Google** (up to 120 chars).
- Device deletion (`FcmClient.cs:214-225`): 404 `UNREGISTERED`, or 400 `INVALID_ARGUMENT` naming no field or naming `message.token` gives `InvalidToken`; the sender deletes the `USER_DEVICES` row (`PushNotificationSender.cs:131-136`). INVALID_ARGUMENT on another field: device kept (:146-149).
- Logs (`PushNotificationSender.cs`, doc :16-17): device removed with `deviceId` and FCM reason (:134-135), retryable with deviceId, HTTP code, FCM code (:140-141), payload rejected with notificationId and field (:148-149), failed (:151-152), per notification summary with notificationId, type, status, counts (:177-179), loop error with exception type only (:44). FcmClient logs nothing (`FcmClient.cs:142-144`). No token, no text in logs.

### 8.3 NOTIFICATIONS table

`NotificationConfiguration.cs:16-68`, entity `Notification.cs:10-38`: per row `NOTIFICATION_ID`, `NOTIFICATION_USER_ID` (recipient), `TYPE`, `TITLE` (100), `BODY` (200, so the chat preview text), `DATA` (jsonb ids), `STATUS`, `ATTEMPT_COUNT`, `NEXT_ATTEMPT_DATE`, `SENT_DATE`, `ERROR` (short code), `CLICKED_DATE`, `CREATED_DATE`, `UPDATED_DATE` (:20-55). FK to USERS with **Restrict** (:61-62).
Purge: grep `ExecuteDelete|Purge|Cleanup|Retention` in Infrastructure (migrations excluded): only `RefreshTokenPurgeService` (AUTH_REFRESH_TOKENS, 30 days), device deletions and logout. **No purge of NOTIFICATIONS**: rows (including the 120 char chat preview) are kept indefinitely. Expiry (`PushNotificationSender.cs:26, :107-110`) only marks an unsent row FAILED after 24 h, it does not delete it.

### 8.4 What stops notifications

- Logout: `LogoutRequest(RefreshToken, DeviceToken?)` (`Mentora.Core/DTOs/Auth/LogoutRequest.cs:3`); when `DeviceToken` is given, the caller's device row is deleted (`AuthService.cs:308-313`). Without it, the device stays registered.
- `DELETE /api/v1/devices` (8.1).
- Preferences read at compose time (`NotificationComposer.cs:115-131`, missing row = true):
  - `CoachParameterNotifMessages` blocks chat to coach (:34-35); `CoachParameterNotifNewBooking` blocks booking to coach (:54); `CoachParameterNotifBookingCancelled` blocks cancel to coach (:79).
  - `MemberParameterNotifMessages` blocks chat to member (:42-43).
  - Not checked: member booking and cancel notifications (:63-73, :88-98, always sent), member joined (:100-113, always sent to every coach of the member).
  - Stored but never read by the composer: `MemberParameterNotifSessionReminders`, `MemberParameterNotifMarketing`, `CoachParameterNotifMarketing` (only `MemberParameterService.cs:63-64, :100-101` and `CoachParameterService.cs:73, :119`).

## 10. Open questions for Francois

**10.1 Nom d'un modèle supprimé.** Aujourd'hui un modèle supprimé (IS_ACTIVE false) garde son nom réservé, parce que l'index n'a pas de filtre (4.1, cas 4.3 b).
- A : garder l'index tel quel, renvoyer 409 `PROGRAM_TEMPLATE_NAME_TAKEN` avec `isActive: false`, l'app affiche "nom déjà utilisé par un modèle supprimé". Aucune migration.
- B : migration qui recrée l'index avec `WHERE "PROGRAM_TEMPLATE_IS_ACTIVE"`, le nom redevient libre après suppression. Il faut alors aussi bloquer un PUT sur un modèle inactif (cas 4.3 g).
- Recommandation : **A** pour le lot 16 (pas de migration, plus petit changement), B à rediscuter si PJ le demande.

**10.2 Casse et accents.** L'index compare le nom exactement : `Force` et `force` sont acceptés tous les deux (4.3 e).
- A : rester exact, comme l'index (le pré-contrôle ne refuse jamais ce que la base accepte).
- B : comparaison insensible à la casse et aux accents comme les exercices (EXERCISE_NAME_TAKEN), ce qui demande un nouvel index fonctionnel pour être sûr en concurrence.
- Recommandation : **A**.

**10.3 Deuxième duplication d'un modèle par l'app.** Avec la correction, la deuxième copie "(copie)" reçoit un 409 au lieu d'un 500 (4.8).
- A : l'API renvoie 409 et l'app propose un autre nom (ou ajoute elle-même "(copie 2)").
- B : ajouter une route serveur `POST /coach/program-templates/{id}/duplicate` qui choisit un nom libre, comme pour les modèles de séance.
- Recommandation : **A** pour le lot 16 (pas de nouvelle route, l'app gère le 409), B si PJ préfère ne pas gérer le nom côté app.

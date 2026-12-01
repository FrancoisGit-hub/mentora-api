# Lot 16.1 runtime evidence

Branch `feature/lot_16`, base `8038733`, 16.0 inventory committed as `e215a5d`. Local run, 2026-11-30, API in Development with `Email__Provider=Logging`, local PostgreSQL (container `mentora-postgres-local`). Run start date read from the database before the first write: `2026-11-30 12:51:05 UTC`. Every fixture name starts with `l16-`, except the P6 fixture, which carries a Mentora template name on purpose.

Ids are replaced by `<id>`. No token, code, email address or log line appears below. The second coach address is written `<coach2-email>`. The Mentora template name is written `<mentora-template-name>` (it contains a typographic dash, which this file must not carry).

## 1. Context

Points 1, 3 and 4 of PJ's note of 28/11 were checked at runtime, and the 500 on a duplicate program template name was fixed (409 instead).

Files changed by the code commit: `Mentora.Infrastructure/Services/ProgramTemplateService.cs` and `Mentora.API/Controllers/Coach/CoachProgramTemplatesController.cs` (two `[ProducesResponseType(409)]` attributes). No migration, no NuGet package, no configuration file touched.

Builds (the .NET output is localized, so warnings were counted as unique warning lines):

| Build | Errors | Warnings |
|---|---|---|
| `dotnet build --no-incremental` on `8038733`, before the change | 0 | 19 |
| `dotnet build` after the change | 0 | 2 (incremental, only the projects rebuilt) |
| `dotnet build --no-incremental` after the change | 0 | 19 |

Same warning count before and after.

## 2. Decision A (30/11)

- 409 on POST and on PUT when the coach already has another template with exactly the same name: after trim, same case, same accents.
- Active or soft deleted does not matter. The unique index `IX_PROGRAM_TEMPLATES_COACH_NAME` covers both, so a deleted template keeps its name reserved.
- A name used by a Mentora template (`coachId` null) is never a conflict for a coach.
- A PUT that keeps its own name is never a conflict.
- Priority order: ownership 404, then validation 422, then name conflict 409.
- Safety net: two simultaneous requests that both pass the check hit the unique index. `SaveChangesAsync` is wrapped, and a `DbUpdateException` carrying a Postgres unique violation on that exact constraint name becomes the same 409 (with `existingIsActive` null). Any other `DbUpdateException` is rethrown unchanged.
- Conflict body: `error` is `A program template with this name already exists.`, `details` is `{ reason: "PROGRAM_TEMPLATE_NAME_TAKEN", existingIsActive: <bool or null> }`, same convention as the other app routes.
- Implementation note: one query returns the existing row's `isActive` (`FirstOrDefaultAsync` on a projected nullable bool) instead of an `AnyAsync`, because the answer needs that value. Still one round trip.

## 3. Before the change (API started on the unchanged code)

| Step | Request | Status | Body |
|---|---|---|---|
| 4a | POST program-templates, name `l16-Template A` | 201 | the created template |
| 4b | same POST again | **500** | `{"success":false,"data":null,"error":"An unexpected error occurred.","statusCode":500}` |
| 4c | GET by id, GET list (`scope=MINE`) | 200, 200 | key order saved for P10 |

## 4. Proofs after the change

Coach 1 is the existing local coach. Coach 2 was created through the admin route `POST /api/v1/admin/coaches` (admin OTP login, first name `l16`, last name `Coach2`, address `<coach2-email>`): 201, then it logged in through the coach OTP flow. Every request below is sent by the coach named in the step.

The template body used for every fixture is a minimal valid one: goal `GENERAL_FITNESS`, `durationWeeks` 1, one MICROCYCLE block (`weekNumber` 1, no session). Only `name` varies.

### P1. Same name as an active template of the same coach: OK

Request: POST with name `l16-Template A` (template A is active).

Status 409:
```
{"success":false,"data":null,"error":"A program template with this name already exists.","details":{"reason":"PROGRAM_TEMPLATE_NAME_TAKEN","existingIsActive":true},"statusCode":409}
```

### P2. Name of a deleted template: OK

Requests: POST `l16-Template D` (201), DELETE it (204), POST `l16-Template D` again.

Status 409:
```
{"success":false,"data":null,"error":"A program template with this name already exists.","details":{"reason":"PROGRAM_TEMPLATE_NAME_TAKEN","existingIsActive":false},"statusCode":409}
```

### P3. Same name with a different case: OK

Request: POST with name `l16-template a`. Status 201, `data.name` is `l16-template a`. The comparison is exact, so case differences are allowed (documented behaviour).

### P4. Leading and trailing spaces around an existing name: OK

Request: POST with name `  l16-Template A  `. Status 409, same body as P1 (`existingIsActive` true). The trim applies.

### P5. Rename on PUT: OK

Fixtures: B (`l16-Template B`) and C (`l16-Template C`), both 201.

| Request | Status | Body |
|---|---|---|
| PUT B with the name of C | 409 | `details.reason` PROGRAM_TEMPLATE_NAME_TAKEN, `existingIsActive` true |
| PUT B keeping its own name | 200 | template B, `updatedDate` moved |
| PUT B with the name of the deleted D (extra) | 409 | `existingIsActive` false |

### P6. Exact name of a Mentora template: OK

Request: POST with the name `<mentora-template-name>` (a Mentora template taken from the list, `coachId` null). Status 201, `data.coachId` is the coach id, `data.name` equals that name. A second identical POST by the same coach then gives 409 with `existingIsActive` true (the first POST is now the coach's own row, as the rule says).

The first attempt of this proof returned 400 only because the PowerShell 5.1 client mangled the accented characters of the request body. After sending the body as UTF-8 bytes, the answer above came back. The API behaved correctly in both cases.

### P7. Same name used by another coach: OK

Request by coach 2: POST with name `l16-Template A`. Status 201, `data.coachId` is the coach 2 id.

### P8. Ownership and validation keep priority: OK

| Request | Status | Body |
|---|---|---|
| PUT on the id of a Mentora template, body name `l16-Template A` (taken by coach 1) | 404 | `{"success":false,"data":null,"error":"Program template <id> not found.","statusCode":404}` |
| POST with no block (`body.blocks` empty), name `l16-Template A` (taken) | 422 | `{"success":false,"data":null,"error":"Validation failed.","statusCode":422,"errors":{"Body.Blocks":["At least one block is required."]}}` |

### P9. Concurrency: OK (with a note on the log)

Two POST with the same new name `l16-Race`, started together from two `HttpClient` tasks.

Statuses: **201 and 409**, never a 500. The 409 body:
```
{"success":false,"data":null,"error":"A program template with this name already exists.","details":{"reason":"PROGRAM_TEMPLATE_NAME_TAKEN","existingIsActive":null},"statusCode":409}
```
`existingIsActive` is null: this answer came from the safety net (the pre-check had passed for both requests), which confirms the net works.

Count of `fail:` lines in `api-after.log` (whole run): **2** (0 before the parallel POST). The expected value was 0. Classified by count only, without reading the log content:
- 1 line from `Microsoft.EntityFrameworkCore.Database.Command[20102]` (failed command),
- 1 line from `Microsoft.EntityFrameworkCore.Update[10000]` (exception while saving changes),
- 0 line from the application or from the exception middleware, 0 other.

Both lines are EF Core's own error level logging of the unique violation that the safety net then converts into the 409. No unhandled exception reached the middleware and the HTTP answer is 409. The count is 0 on every run where the pre-check catches the duplicate (P1 to P8: no `fail:` line).

### P10. Contract: OK

GET `/api/v1/coach/program-templates/{id}` and one item of the list (`scope=MINE`) have the same keys in the same order as before the change, and the envelope keys are unchanged.

- GET by id, `data`: `programTemplateId, coachId, name, description, goal, durationWeeks, body, isActive, createdDate, updatedDate`.
- List item: the same without `body`.
- Envelope: `success, data, error, statusCode`.

Only the 409 on POST and PUT is new.

## 5. Answers for PJ

### Q1. coachId on a template of the coach and on a Mentora template

GET `/api/v1/coach/program-templates/{id}` for a coach template, status 200:
```
{"success":true,"data":{"programTemplateId":"<id>","coachId":"<id>","name":"l16-Template A","description":"l16 fixture","goal":"GENERAL_FITNESS","durationWeeks":1,"body":{"bodyVersion":1,"blocks":[{"level":"MICROCYCLE","name":"l16-block","position":1,"weekNumber":1,"loadPercent":null,"blocks":[],"sessions":[]}]},"isActive":true,"createdDate":"2026-11-30T13:31:30.353682Z","updatedDate":"2026-11-30T13:31:30.353682Z"},"error":null,"statusCode":200}
```
`coachId` is the coach id.

GET for a Mentora template, status 200 (the body is 17 454 characters, so only the head and the shape are kept here):
```
{"success":true,"data":{"programTemplateId":"<id>","coachId":null,"name":"<mentora-template-name>","description":"Programme 4 semaines pour débuter la prise de masse musculaire, 3 séances par semaine.","goal":"MUSCLE_GAIN","durationWeeks":4,"body":{ ...abridged: bodyVersion 1, one MACROCYCLE > one MESOCYCLE > four MICROCYCLE blocks, three sessions each... },"isActive":true,"createdDate":"2026-08-12T08:49:37.473805Z","updatedDate":"2026-08-12T08:49:37.473805Z"},"error":null,"statusCode":200}
```
`coachId` is **null**.

One list item of each (`GET /api/v1/coach/program-templates`, no `body`):
```
coach item:   {"programTemplateId":"<id>","coachId":"<id>","name":"l16-template a","description":"l16 fixture","goal":"GENERAL_FITNESS","durationWeeks":1,"isActive":true,"createdDate":"2026-11-30T14:26:59.961714Z","updatedDate":"2026-11-30T14:26:59.961714Z"}
Mentora item: {"programTemplateId":"<id>","coachId":null,"name":"<mentora-template-name>","description":"Programme 4 semaines pour débuter la prise de masse musculaire, 3 séances par semaine.","goal":"MUSCLE_GAIN","durationWeeks":4,"isActive":true,"createdDate":"2026-08-12T08:49:37.473805Z","updatedDate":"2026-08-12T08:49:37.473805Z"}
```
Verdict: OK. `coachId` is the coach id for the coach's templates and null for Mentora templates, on both the detail and the list.

### Q3. sessionNode of a session template carries no id

Important limit: the local database holds **no platform session template** (0 rows in `SESSION_TEMPLATES`, and no seeder in the repository creates them). The proof was therefore run on a coach owned fixture `l16-Session template`, created through the existing POST route (one circuit, one exercise). The detail route builds `sessionNode` with the same code for both kinds, but a platform template was not exercised. It should be re-run on the VPS where platform templates exist.

GET `/api/v1/coach/session-templates/{id}`, status 200. Keys of `data`: `id, name, description, nature, sessionType, isPlatform, sourceCode, circuitCount, exerciseCount, createdAt, updatedAt, circuits, sessionNode` (`isPlatform` is false for this fixture).

`sessionNode`:
```
{"name":"l16-Session template","type":"AUTONOME","nature":"STANDARD","dayOfWeek":1,"position":1,"circuits":[{"name":"l16-circuit","position":1,"mode":"SERIE_SIMPLE","rounds":null,"restBetweenRoundsSeconds":null,"restSecondsAfterExercices":null,"note":null,"exercises":[{"exerciseId":"<id>","position":1,"loadType":"BODYWEIGHT","prescribedSets":3,"prescribedReps":10,"prescribedWeightKg":null,"restSecondsAfterSeries":null,"workSeconds":null,"restWorkSeconds":null,"customNote":null}]}]}
```
Count by a recursive walk of the parsed JSON: keys named `id` in `sessionNode`, its circuits and its exercises: **0**. (The only `id` key of `data` is the template id at the top level, outside `sessionNode`.) `exerciseId` is the catalog reference, not a node id.

Verdict: OK for the fixture, not yet proven on a platform template.

Wording note: PJ's "blocks" in a session are called circuits in this API. The periodization levels (macro, meso, micro cycles) are the program "blocks".

### Q4. PUT training program: nodes without id are inserted

Fixture `l16-Program` created through the existing route `POST /api/v1/coach/members/{memberId}/training-programs` (201, no previous active program, so `archivedProgramId` is null): one MICROCYCLE block, one session `l16-session` (AUTONOME), one circuit, one exercise.

PUT `/api/v1/coach/training-programs/{programId}`: existing block, session, circuit and exercise sent with their ids, plus a **new session** (`l16-new-session`, position 2, day 3) holding **one new circuit** (`l16-new-circuit`) and **one new exercise**, none of the three carrying any `id` key. Keys sent for the new session: `circuits, dayOfWeek, name, position, type`; new circuit: `exercises, mode, name, position`; new exercise: `exerciseId, loadType, position, prescribedReps, prescribedSets`.

Status **200**. The new nodes come back with new ids, all different from the existing ones; the existing session keeps its id. Response (ids masked, accents as returned):
```
{"success":true,"data":{"programId":"<id>","coachId":"<id>","memberId":"<id>","templateId":null,"name":"l16-Program","goal":"GENERAL_FITNESS","startDate":"2026-12-07","durationWeeks":1,"weekOffset":0,"status":"ACTIVE","createdDate":"2026-11-30T14:36:48.523382Z","updatedDate":"2026-11-30T14:36:51.5621124Z","blocks":[{"programBlockId":"<id>","parentId":null,"level":"MICROCYCLE","name":"l16-block","position":1,"weekNumber":1,"loadPercent":null,"blocks":[],"sessions":[{"programSessionId":"<id>","name":"l16-session","type":"AUTONOME","nature":"STANDARD","dayOfWeek":1,"position":1,"status":"PLANNED","date":"2026-12-07","completedDate":null,"memberFeedback":null,"coachNote":null,"sessionId":null,"circuits":[{"programCircuitId":"<id>","name":"l16-circuit","position":1,"mode":"SERIE_SIMPLE","rounds":null,"restBetweenRoundsSeconds":null,"restSecondsAfterExercices":null,"note":null,"exercises":[{"programExerciseId":"<id>","exerciseId":"<id>","exerciseName":"Développé couché barre","exerciseInstructions":"...","exerciseVideoUrl":null,"exerciseImageUrl":null,"exerciseMuscleGroup":"CHEST","exerciseEquipment":"BARBELL","position":1,"loadType":"BODYWEIGHT","customNote":null,"prescribedSets":3,"prescribedReps":10,"prescribedWeightKg":null,"restSecondsAfterSeries":null,"workSeconds":null,"restWorkSeconds":null,"actualSets":null,"actualReps":null,"actualWeightKg":null,"actualRpe":null,"memberFeedback":null,"lastPerformed":null,"video":null}]}]},{"programSessionId":"<id>","name":"l16-new-session","type":"AUTONOME","nature":"STANDARD","dayOfWeek":3,"position":2,"status":"PLANNED","date":"2026-12-09","completedDate":null,"memberFeedback":null,"coachNote":null,"sessionId":null,"circuits":[{"programCircuitId":"<id>","name":"l16-new-circuit","position":1,"mode":"SERIE_SIMPLE","rounds":null,"restBetweenRoundsSeconds":null,"restSecondsAfterExercices":null,"note":null,"exercises":[{"programExerciseId":"<id>","exerciseId":"<id>","exerciseName":"Développé couché barre","exerciseInstructions":"...","exerciseVideoUrl":null,"exerciseImageUrl":null,"exerciseMuscleGroup":"CHEST","exerciseEquipment":"BARBELL","position":1,"loadType":"BODYWEIGHT","customNote":null,"prescribedSets":3,"prescribedReps":10,"prescribedWeightKg":null,"restSecondsAfterSeries":null,"workSeconds":null,"restWorkSeconds":null,"actualSets":null,"actualReps":null,"actualWeightKg":null,"actualRpe":null,"memberFeedback":null,"lastPerformed":null,"video":null}]}]}]}]},"error":null,"statusCode":200}
```
(`exerciseInstructions` is abridged to `...`; the rest is as returned.)

One 422 case: same PUT, but the new circuit's only exercise is sent at position 2. Status **422**, exact body:
```
{"success":false,"data":null,"error":"Validation failed.","statusCode":422,"errors":{"Body.Blocks[1].Sessions[2].Circuits[1].Exercises":["Positions must be unique and contiguous starting from 1 (found: 2)."]}}
```
The key uses the 1-based position values of the nodes, not array indexes.

Verdict: OK.

## 6. Summary

| Item | Result |
|---|---|
| P1 same name, active | OK |
| P2 same name, deleted | OK |
| P3 different case | OK |
| P4 trim | OK |
| P5 PUT rename and keep | OK |
| P6 Mentora name | OK |
| P7 other coach | OK |
| P8 ownership and validation priority | OK |
| P9 concurrency | OK for statuses (201 and 409); `fail:` count 2, explained above, expected was 0 |
| P10 contract | OK |
| Q1 coachId | OK |
| Q3 sessionNode without id | OK on a coach fixture; no platform template exists locally |
| Q4 PUT inserts nodes without id, 422 case | OK |
| Warnings, before and after | 19 and 19 |

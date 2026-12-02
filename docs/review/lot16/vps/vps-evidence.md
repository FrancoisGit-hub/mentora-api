# Lot 16 VPS evidence: 409 on a duplicate program template name (02/12/2026)

Deployment of feature/lot_16 (ae615a3 code, cb49443 local evidence, 49b59f4 review report, b3d7b6b runbook section "Lot 16 (02/12)") on api-demo and api-prod, after docs/review/lot16/review-wave1.md (0 BLOCKER, 0 SHOULD, 3 BACKLOG). Times are UTC (VPS clock). No secret, login code, token, address or account id is recorded here: the demo account is called "the demo coach without students".

## 1. Image

- Built on the PC from b3d7b6b (clean tree): `docker build --platform linux/amd64 -f Mentora.API/Dockerfile -t mentora-api:lot16 .`, finished in 190.6 s.
- Search for a Firebase key file inside the image: `0`.
- Saved and compressed: 255236639 bytes, sent by scp (243 MB in 01:22).
- VPS disk before the upload: `/dev/vda1 232G 13G 219G 6% /`.
- VPS: `Loaded image: mentora-api:lot16`, id `068f8cfe4d0d`, created 2026-12-02 06:02:22 UTC.
- Images before the switch: api-prod `mentora-api:lot14ter`; api-demo `mentora-api:latest`, same id `bc6b9edf9593` as `mentora-api:lot14ter`.

## 2. Backups (06:05 UTC, before any change)

- `~/backup-20261202-0605.dump` (api-demo database), 572K.
- `~/backup-prod-20261202-0605.dump` (mentora_prod), 559K.
- `~/backup-media-demo-20261202-0605.tgz`, 180K; `~/backup-media-prod-20261202-0605.tgz`, 3.1M.
- `docker-compose.yml.pre-lot16`, 4256 bytes (same size as `docker-compose.yml`).

## 3. Read-only checks before the switch

| Check | mentora_db (api-demo) | mentora_prod |
|---|---|---|
| Last migration | 20261124234929_Lot14_9b_Notifications | 20261124234929_Lot14_9b_Notifications |
| Coach program templates (of which soft deleted) | 21 (10) | 2 (0) |
| Active platform session templates | 0 | 0 |

Each query ran in `BEGIN READ ONLY` ended by `ROLLBACK`. Startup lines saved before the switch: 13 lines for api-demo, 15 lines for api-prod (`~/l16-lignes-*-avant.txt`).

## 4. api-demo

- `mentora-api:pre-lot16` = previous `latest` (bc6b9edf9593); `latest` = `mentora-api:lot16`; `docker compose up -d --no-deps --force-recreate api`.
- Count of `Applying migration`: `0`.
- `Application started`, no `fail:`, `crit:` or `Exception` line.
- Startup lines after the switch: `diff` with the saved lines is empty (`lignes identiques`).
- `/api/v1/health` of api-demo: `200`.

## 5. Functional check on api-demo

- Account: the demo coach without students (not a real mailbox). Start time read in the database: 2026-12-02 06:09:15 UTC.
- `POST /api/v1/auth/otp/request`: `200`. The login code was read from the api-demo logs by a script (6 digits) and never displayed; the access token was kept in a shell variable (`jeton lu=oui`) and never displayed.
- `POST /api/v1/coach/program-templates` with the name `L16 test nom en double`, first call: `201` (`programTemplateId` read).
- Same call again: `409` with `"success":false`, `"error":"A program template with this name already exists."`, `"reason":"PROGRAM_TEMPLATE_NAME_TAKEN"`, `"existingIsActive":true`, `"statusCode":409`.
- Q3 on a platform session template: not run, because api-demo and PROD have 0 active platform session templates (section 3). The same method builds `sessionNode` for coach and platform templates (`ToResponse`, Mentora.Infrastructure/Services/SessionTemplateService.cs lines 305 to 336 on main, not touched by lot 16), and Q3 is proved on a coach template in docs/review/lot16/16.1/runtime-evidence.md.

## 6. Cleanup on api-demo

- Script bounded by the template id, the coach id, the exact name and the start time, with a guard that stops unless exactly one target exists.
- Dry run ended by `ROLLBACK`: `cibles` 1, `programmes_lies` 0, `DO`, `DELETE 1`, `restant` 0, `ROLLBACK`.
- Same script ended by `COMMIT`: `cibles` 1, `programmes_lies` 0, `DO`, `DELETE 1`, `restant` 0, `COMMIT`.
- `GET /api/v1/coach/program-templates/{id}` afterwards: `404`.
- Script file deleted and shell variables unset. The login rows created for the demo coach (code and session) stay in the database, as in earlier runs.

## 7. Second start of api-demo

- `docker compose up -d --no-deps --force-recreate api`: count of `Applying migration` `0`, `Application started`, no `fail:` or `crit:` line.

## 8. api-prod

- `image:` line of api-prod found from its service: line 53, `    image: mentora-api:lot14ter`.
- Copy changed by awk on that line only; `diff`: `53c53`, `mentora-api:lot14ter` to `mentora-api:lot16`.
- After `mv`: `compose valide`; images `mentora-api:latest` (api) and `mentora-api:lot16` (api-prod).
- `docker compose up -d --no-deps --force-recreate api-prod`: count of `Applying migration` `0`, `Application started`, no `fail:`, `crit:` or `Exception` line.
- Startup lines after the switch: `diff` with the saved lines is empty (`lignes identiques`).
- `docker inspect` of mentora-api-prod: `mentora-api:lot16`.
- `/api/v1/health` of api-prod: `200`.
- No test data was written in PROD.

## 9. Archives

- VPS: `rm ~/mentora-api-lot16.tar.gz`, then `ls`: `No such file or directory`.
- PC: `Remove-Item "$env:TEMP\mentora-api-lot16.tar.gz"`, then `Test-Path`: `False`.
- Kept until the merge: `mentora-api:pre-lot16`, `mentora-api:lot14ter`, `docker-compose.yml.pre-lot16` and `~/l16-lignes-*.txt`.

## 10. Rollback (not used)

- api-demo: `docker tag mentora-api:pre-lot16 mentora-api:latest`, then recreate `api`.
- api-prod: copy `docker-compose.yml.pre-lot16` back, `docker compose config --quiet`, then recreate `api-prod`.
- No migration to undo: lot 16 does not change the database.

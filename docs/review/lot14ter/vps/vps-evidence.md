# Lot 14ter VPS evidence: store review accounts in PROD (26/11/2026)

Deployment of feature/lot_14ter (0dbfbf3 code, 09d1686 local evidence) on api-demo and api-prod, after docs/review/lot14ter/review-wave1.md (0 BLOCKER, 0 SHOULD, 5 BACKLOG). Times are UTC (VPS clock). No secret, code, token or review address is recorded here: the two review addresses and the code live only in the VPS .env.

## 1. Image

- Built on the PC from 09d1686 (clean tree): `docker build --platform linux/amd64 -f Mentora.API/Dockerfile -t mentora-api:lot14ter .`, finished in 86.9 s.
- Saved and compressed: 255294554 bytes, sent by scp (243 MB).
- VPS: `Loaded image: mentora-api:lot14ter`.

## 2. Backup

- `~/backup-prod-20261126-1026.dump`, 472K, taken at 10:26 UTC before any change (no migration in this lot).

## 3. Environment file

- `tail -c1 .env | wc -l` = 1 (final newline present).
- Two lines appended without display: STORE_REVIEW_EMAILS (the two review addresses) and STORE_REVIEW_CODE (6 digits drawn with shuf on the VPS, refused codes of 14ter.B excluded). `grep -c '^STORE_REVIEW_' .env` = 2.

## 4. Compose

- Saved as `docker-compose.yml.pre-lot14ter`.
- Edited with awk on the exact lines: `replaced=1 inserted=2`.
- Diff: `53c53` (api-prod image `mentora-api:lot14w3` to `mentora-api:lot14ter`) and `66a67,68` (after `EmailRouting__ProductionBcc`, api-prod only): `- StoreReview__Emails=${STORE_REVIEW_EMAILS}` and `- StoreReview__Code=${STORE_REVIEW_CODE}`.
- `docker compose config --quiet`: OK.

## 5. api-demo

- `mentora-api:pre-lot14ter` = previous `latest`; `latest` = `mentora-api:lot14ter`; recreated with `docker compose up -d --no-deps --force-recreate api`.
- Startup lines: `[REVIEW] storeReview enabled=False accounts=0`, `[PUSH] configured=True projectId=mentora-69209 pollSeconds=3 maxAttempts=3`, `Application started`. No migration applied, no fail or crit line.

## 6. api-prod

- Recreated with `docker compose up -d --no-deps --force-recreate api-prod`.
- Startup lines: `[EMAIL] routing mode=PRODUCTION provider=Smtp testRecipients=4 productionBcc=2`, `[REVIEW] storeReview enabled=True accounts=2`, `[PUSH] configured=True projectId=mentora-69209 pollSeconds=3 maxAttempts=3`, `Application started`. No migration applied, no fail or crit line.
- `curl -s -o /dev/null -w "%{http_code}" https://api.mentorapp.fr/api/v1/health` from the VPS: 200.

## 7. Review accounts

- Review coach "John Doe" created at 10:36 UTC in the admin "Coachs" screen in PROD (test in Chrome): banner "Coach créé", list of 5 coaches, state Actif, 0 students. Its welcome mail goes to a mailbox that does not exist (accepted).
- From the PC, against PROD, with the review code typed in a masked prompt and never displayed:
  - review coach: otp/request then otp/verify with the review code: success, `isCoach=True`;
  - POST /api/v1/coach/members with the coach token for the review student "Jane Doe": `isNewAccount=True isPrimary=True`;
  - review student: otp/request then otp/verify with the review code: success, `isCoach=False`.

## 8. Rollback (not used)

- api-prod: restore `docker-compose.yml.pre-lot14ter`, then `docker compose config --quiet && docker compose up -d --no-deps --force-recreate api-prod` (image lot14w3, the two StoreReview lines gone).
- api-demo: `docker tag mentora-api:pre-lot14ter mentora-api:latest`, then recreate `api`.
- No migration to undo. The two review accounts stay in the database; without the StoreReview settings they receive normal random codes by mail.

## 9. Archives

- VPS (30/11): `rm -f ~/mentora-api-lot14ter.tar.gz`, then `ls` reports no such file.
- PC (30/11): `Remove-Item "$env:TEMP\mentora-api-lot14ter.tar.gz"`, then `Test-Path` False.

## 10. Remaining

- BACKLOG B1 to B5 of docs/review/lot14ter/review-wave1.md.
- Lot 22 (numbering of 28/11): student-only soft delete with team alert, purge within the day, site texts.
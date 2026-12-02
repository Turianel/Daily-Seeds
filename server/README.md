# Daily Seeds server

Cloudflare Worker + D1 database for seeds, run checkpoints, scoring and the leaderboard.
Design and rules: `../DESIGN.md` sections 4 and 5.

## Local development

```
npm install
cp .dev.vars.example .dev.vars          # AUTH_MODE=trust, local secrets
npm run db:migrate:local
npm run dev                             # http://127.0.0.1:8787
npm test                                # unit tests (seed math, periods, score, categories)
node test/e2e.local.ts                  # full cycle against the running dev server
```

The admin page is at `http://127.0.0.1:8787/admin`. Use the token from `.dev.vars`.

## First deploy (account owner)

1. `npx wrangler login`: confirm in the browser.
2. `npx wrangler d1 create dailyseeds`: put the printed `database_id` into `wrangler.toml`.
3. `npm run db:migrate:remote`
4. Secrets. Each command asks for the value, which never enters a file:
   ```
   npx wrangler secret put STEAM_WEB_API_KEY
   npx wrangler secret put SEED_SECRET      # long random string
   npx wrangler secret put ADMIN_TOKEN      # long random string
   ```
   A random string can be generated with
   `node -e "console.log(require('crypto').randomBytes(32).toString('hex'))"`.
5. `npm run deploy`: prints the URL `https://dailyseeds.<subdomain>.workers.dev`.

Changing `SEED_SECRET` later changes every seed, so do not change it while a period is running.

## Admin

`https://<worker>/admin` has:
- the mod registry (vanilla / prepared / modded / banned) and the unknown mods seen in runs;
- game builds: a pending build is decided as the same generation or a new one; also the minimum mod version;
- the runs of a period, picked from a list (hide a run, ban a player).

Rating (not live): `GET /v1/admin/rating/preview?period=<id>` shows the points a period would award;
`POST /v1/admin/rating/award?period=<id>` writes them. The hourly cron awards closed periods only after the
setting `rating_enabled` is set to `1` (`PUT /v1/admin/settings/rating_enabled`).

Every admin action uses the `/v1/admin/*` API with `Authorization: Bearer <ADMIN_TOKEN>`, so it can
also be scripted with curl.

Public leaderboard: `https://<worker>/leaderboard`.

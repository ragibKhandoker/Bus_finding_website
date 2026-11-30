<div align="center">

<img src="../frontend/public/favicon.svg" alt="SmartCommute logo" width="88">

# SmartCommute

**Find the right bus across Dhaka, share a ride, and keep your fares and trips in one place.**

A full-stack, mobile-first web app for Dhaka's bus commuters, with a React frontend, an ASP.NET Core API and a
PostgreSQL database, deployed and live.

<a href="https://smartcommute-dhaka.vercel.app"><img src="https://img.shields.io/badge/Live_demo-smartcommute--dhaka.vercel.app-19865e?style=for-the-badge&logo=vercel&logoColor=white" alt="Live demo"></a>
<a href="https://smartcommute-dhaka-api.onrender.com/health"><img src="https://img.shields.io/badge/API-online-2a7da5?style=for-the-badge&logo=render&logoColor=white" alt="API"></a>

<img src="https://img.shields.io/badge/React_18-20232a?logo=react&logoColor=61dafb" alt="React 18">
<img src="https://img.shields.io/badge/Vite_6-646cff?logo=vite&logoColor=white" alt="Vite 6">
<img src="https://img.shields.io/badge/ASP.NET_Core-.NET_10-512bd4?logo=dotnet&logoColor=white" alt="ASP.NET Core .NET 10">
<img src="https://img.shields.io/badge/PostgreSQL-Neon-4169e1?logo=postgresql&logoColor=white" alt="PostgreSQL on Neon">
<img src="https://img.shields.io/badge/EF_Core-migrations-512bd4?logo=dotnet&logoColor=white" alt="EF Core">
<img src="https://img.shields.io/badge/Leaflet-OpenStreetMap-199900?logo=leaflet&logoColor=white" alt="Leaflet and OpenStreetMap">
<img src="https://img.shields.io/badge/Tests-Vitest_%2B_xUnit-6e9f18?logo=vitest&logoColor=white" alt="Vitest and xUnit">

[Live demo](https://smartcommute-dhaka.vercel.app) · [Screenshots](#screenshots) · [Performance](#performance) · [Features](#features) ·
[Tech stack](#tech-stack) · [Database](#database-structure) · [Architecture](#architecture-model--view--controller) ·
[Run it locally](#getting-started)

</div>

---

## At a glance

| 🚌 **196** bus routes | 🚏 **323** stops | 🗄️ **72** database tables | 🧪 **960+** automated tests |
| :---: | :---: | :---: | :---: |
| 🌗 **3** themes (light, dark, night) | 🌐 **2** languages (English, বাংলা) | 📱 Phone + desktop layouts | 🚀 Auto-deploy on every push |

## Live links

<table>
  <tr>
    <td align="center" width="33%">
      <h3>🌐 Website</h3>
      <a href="https://smartcommute-dhaka.vercel.app"><img src="https://img.shields.io/badge/Open_the_app-19865e?style=for-the-badge&logo=googlechrome&logoColor=white" alt="Open the app"></a>
      <br><br>
      <a href="https://smartcommute-dhaka.vercel.app"><code>smartcommute-dhaka.vercel.app</code></a>
      <br><br>
      <img src="https://img.shields.io/badge/Hosted_on-Vercel-000000?logo=vercel&logoColor=white" alt="Hosted on Vercel">
      <br>
      <sub>React + Vite · works on any phone or computer</sub>
    </td>
    <td align="center" width="33%">
      <h3>⚙️ REST API</h3>
      <a href="https://smartcommute-dhaka-api.onrender.com/health"><img src="https://img.shields.io/badge/Health_check-2a7da5?style=for-the-badge&logo=statuspage&logoColor=white" alt="API health check"></a>
      <br><br>
      <a href="https://smartcommute-dhaka-api.onrender.com"><code>smartcommute-dhaka-api.onrender.com</code></a>
      <br><br>
      <img src="https://img.shields.io/badge/Hosted_on-Render-46e3b7?logo=render&logoColor=white" alt="Hosted on Render">
      <br>
      <sub>ASP.NET Core (.NET 10) · Docker</sub>
    </td>
    <td align="center" width="33%">
      <h3>🗄️ Database</h3>
      <img src="https://img.shields.io/badge/PostgreSQL-72_tables-4169e1?style=for-the-badge&logo=postgresql&logoColor=white" alt="PostgreSQL, 72 tables">
      <br><br>
      <a href="#database-structure"><code>See the schema ↓</code></a>
      <br><br>
      <img src="https://img.shields.io/badge/Hosted_on-Neon-00e599?logo=postgresql&logoColor=white" alt="Hosted on Neon">
      <br>
      <sub>EF Core migrations · serverless Postgres</sub>
    </td>
  </tr>
</table>

> **Note:** the API runs on Render's free plan and sleeps after 15 minutes without traffic, so the first request
> after that can take 30–60 seconds. Every push to `main` redeploys the website and the API automatically.

## Screenshots

The same four pages of the live site on a desktop browser and on an Android phone, shown across the app's three
themes. On desktop the app uses a top navigation bar and wide grids; on phones it becomes app-like, with a bottom tab
bar and stacked cards.

<table>
  <tr>
    <th width="140">Page · theme</th>
    <th>Desktop (1440 × 900)</th>
    <th>Mobile (Android)</th>
  </tr>
  <tr>
    <td align="center"><b>Home</b><br><sub>☀️ Light</sub></td>
    <td><img src="screenshots/home-web.png" alt="Home page, light theme, desktop" width="600"></td>
    <td align="center"><img src="screenshots/home-mobile.png" alt="Home page, light theme, phone" width="220"></td>
  </tr>
  <tr>
    <td align="center"><b>Find a bus</b><br><sub>🌙 Dark</sub></td>
    <td><img src="screenshots/find-bus-web.png" alt="Find a bus page, dark theme, desktop" width="600"></td>
    <td align="center"><img src="screenshots/find-bus-mobile.png" alt="Find a bus page, dark theme, phone" width="220"></td>
  </tr>
  <tr>
    <td align="center"><b>Bus routes</b><br><sub>🌌 Night</sub></td>
    <td><img src="screenshots/bus-routes-web.png" alt="Bus routes page, night theme, desktop" width="600"></td>
    <td align="center"><img src="screenshots/bus-routes-mobile.png" alt="Bus routes page, night theme, phone" width="220"></td>
  </tr>
  <tr>
    <td align="center"><b>Map &amp; fare</b><br><sub>🌙 Dark</sub></td>
    <td><img src="screenshots/map-web.png" alt="Map and fare calculator, dark theme, desktop" width="600"></td>
    <td align="center"><img src="screenshots/map-mobile.png" alt="Map and fare calculator, dark theme, phone" width="220"></td>
  </tr>
</table>

## Performance

[Lighthouse](https://developer.chrome.com/docs/lighthouse) 12 results for the live home page, for a phone (simulated
slow 4G and a 4× slower CPU) and for a desktop.

| | Performance | Accessibility | Best Practices | SEO |
| --- | :---: | :---: | :---: | :---: |
| 📱 **Mobile** | 🟢 **94** | 🟢 **100** | 🟢 **100** | 🟢 **100** |
| 🖥️ **Desktop** | 🟢 **100** | 🟢 **100** | 🟢 **100** | 🟢 **100** |

<table>
  <tr>
    <th align="center" width="50%">📱 Mobile</th>
    <th align="center" width="50%">🖥️ Desktop</th>
  </tr>
  <tr>
    <td><img src="screenshots/lighthouse-mobile-94.png" alt="Lighthouse report for the home page on a phone" width="100%"></td>
    <td><img src="screenshots/lighthouse-desktop-100.png" alt="Lighthouse report for the home page on a desktop" width="100%"></td>
  </tr>
</table>

**How it got there.** The first Lighthouse run scored 58 on mobile and 82 on desktop for performance, and 92 for SEO.
These changes raised that:

- **Pages load on demand.** Every page except Home is split into its own file (`React.lazy`), so the main
  JavaScript went from 688 KB to 320 KB (gzip 180 → 97 KB).
- **Bangla text on demand.** The 350 KB Bangla dictionary loads only for Bangla readers, or on an English visitor's
  first tap.
- **Smaller photos.** Home photos are WebP in three sizes (480, 720 and full width) chosen with `srcset`. On phones,
  the 2nd and 3rd photos of the swipe row (off screen at first) load after the page is shown.
- **Nothing blocks the first paint.** Fonts and the stylesheet load in the background while the splash screen shows,
  which took mobile First Contentful Paint from 5.8 s to about 2 s. The main photo is preloaded, and the splash
  leaves as soon as the app is drawn.
- **No busy work on the main thread.** The blurred backdrop no longer drifts (which forced every glass card to be
  repainted on every frame), and cards no longer measure themselves while the page is first drawn. Desktop Total
  Blocking Time went to 0 ms.
- **SEO 100.** A real `robots.txt` and `sitemap.xml` (the old `/robots.txt` returned the app's HTML).
- **Accessibility 100 on phones and desktops.** Touch targets of at least 24×24 px, text contrast of at least 4.5:1 in
  every theme, and proper combobox roles on the map's place fields (checked on six pages in the light and dark themes).
- **Only what the first screen needs.** The home page loads 216 KB of CSS instead of all 653 KB (the rest follows
  once it is on screen), fonts are served from the site itself, the route list and update check wait until the
  page is shown, and the cursor trail's canvas is only made when the mouse moves.
- **The finished page is the first thing drawn.** The splash screen now only appears on slow loads (after 1.2 s),
  and the home hero no longer slides in.
- **Dialogs and rarely used pages on demand.** The sign-in dialog, the forced password change, the Support and
  Notifications pages, live-location sharing and the styled date/select pop-ups load when first needed (the bell in
  the top bar is its own small file). Main JavaScript: 326 → 250 KB (gzip 99.6 → 78.3 KB).

Lighthouse scores move between runs. On this version, desktop performance measured 93–100 in most runs (median
about 97; the first run after a deploy, with cold caches, can be lower) and mobile 62–94. The reports above are
single runs. Mobile performance swings the most, because a phone's slower processor
magnifies the browser's one-off graphics work on the first frame.

**Measured locally on 30 Nov 2026** (production build, Lighthouse 12.6, three runs each): mobile 78–92 and desktop
82–99, with Accessibility, Best Practices and SEO at 100. Total Blocking Time varied from 18 to 554 ms between runs of
the same build because the machine was also running an Android emulator, so measure on a quiet machine or with
PageSpeed Insights. On mobile the first paint (about 2.2 s) is now held back by the first screen's stylesheet:
235 KB (49 KB gzip), of which about 73 % is not used on the home page. Splitting the CSS per page is the next step
towards a mobile score near 100. (A build-time pre-rendered home page was tried and dropped: it painted earlier, but
React's redraw then counted as blocking time and the score went down.)

## Features

| Area | What users can do |
| --- | --- |
| **Bus search & routes** | Search buses by stop or name, browse every Dhaka route, see stops, fares and occupancy |
| **Trips** | Board a bus and watch the live trip clock; End trip asks *"End this trip?"* first (bus, stop and time shown), and the clock stops the moment it is tapped. Trip history shows one card per trip, grouped under day headings (Today, Yesterday, …) with each day's count and spend, month chips to jump to any month, and 10 trips per page with Newer / Older and page numbers. Each card's **View details** opens a ride receipt: fare and rate, distance / time / gems, bus, times and every stop ridden |
| **Map & fares** | Find stops on the map and estimate distance-based fares |
| **Ride share** | Post a shared ride, browse open rides, send and approve join requests (with gender preference) |
| **Wallet & GPay** | Wallet balance and gems, in-app GPay balance with PIN, recharge and fare payment |
| **Offers** | Cashback, coupons and discounts applied to completed trips |
| **Friends & chat** | Add friends by a 5-character friend code, one-to-one chat with read receipts |
| **Notifications & SOS** | In-app notifications; an SOS alert with live location sent to friends and ride companions |
| **Reviews** | 1–5 star reviews per bus (comments up to 250 characters), replies, likes/dislikes and an average rating |
| **Verification** | Upload a student pass or NID for admin review |
| **Forgot password** | Ask the admin from the sign-in form; the admin sends a 24-hour temporary password, and the user must choose a new password right after signing in with it |
| **Contact admin** | Message the admins (or be messaged by them), with an emergency flag that puts the message at the top of the admin inbox |
| **Travel preferences** | Save several journeys (Home → University, Home → Office…) with the usual bus, time, days, bus type and purpose; view, edit and delete each one |
| **Route & stop suggestions** | Suggest a missing route or stop, or report wrong information; follow, edit or delete it while pending. Admins see what approving would change and approve (updating the official routes and stops in one transaction) or reject with a reason |
| **Admin** | Manage users, answer password requests, reply to user messages, review verification requests and route & stop suggestions, upload real photos of each route's bus |
| **Experience** | Light, dark and night themes; English and Bangla; works on phones and desktops. Every card, box, field and button has a visible edge, and in the dark and night themes each surface is a clear step lighter or darker than what it sits on. Pop-up messages look like a phone's own notification banners |
| **Phone layout** | On phones the site behaves like an app: a bottom tab bar (Commute, Payments, Community), a menu with theme and language, swipeable photos, compact forms and smooth scrolling without rubber-band pull |

> GPay is in-app stored value only — no real payment gateway is connected. SOS is an in-app alert and
> does not contact emergency services (call 999).

## Tech stack

| Layer | Technology |
| --- | --- |
| **Frontend** | React 18, Vite 6, plain CSS with theme variables, Leaflet + OpenStreetMap, Lucide icons |
| **Backend** | ASP.NET Core (.NET 10) MVC API, Entity Framework Core, JWT sign-in, BCrypt password hashing, AES-256-GCM for driver documents |
| **Database** | PostgreSQL on Neon, 72 tables, schema managed by EF Core migrations (applied automatically on start) |
| **Testing** | Vitest + Testing Library (frontend), xUnit with integration tests against PostgreSQL (backend) |
| **Hosting** | Vercel (website), Render with Docker (API), Neon (database), auto-deploy from `main` |

## Database structure

PostgreSQL with **72 tables**, all created and updated by EF Core migrations in
[`backend/Data/Migrations`](../backend/Data/Migrations). Table and column names are `snake_case`; every table has a
UUID primary key. The diagram shows the core tables and how they connect.

<p align="center">
  <img src="screenshots/database-diagram.png" alt="Diagram of the core database tables and their foreign keys" width="900">
</p>

<details>
<summary><b>Key columns of the core tables</b></summary>

| Table | Key columns |
| --- | --- |
| `users` | `id` PK, `name`, `email`, `password_hash`, `role`, `friend_code` |
| `buses` (routes) | `id` PK, `bus_name`, `route_number`, `bus_type`, `base_fare`, `per_km_fare` |
| `bus_stops` | `id` PK, `bus_id` FK, `order`, `name`, `lat`, `lng` |
| `individual_buses` (vehicles) | `id` PK, `bus_id` FK, `bus_code`, `total_passenger_capacity`, `status` |
| `trips` | `id` PK, `user_id` FK, `individual_bus_id` FK, `source`, `destination`, `fare`, `status` |
| `wallets` | `id` PK, `user_id` FK, `balance`, `gems` |
| `reviews` | `id` PK, `bus_id` FK, `user_id` FK, `rating`, `comment` |
| `ride_posts` | `id` PK, `user_id` FK, `source`, `destination`, `departure_at`, `status` |
| `driver_trips` | `id` PK, `driver_id` FK, `bus_id` FK, `assignment_id` FK, `status` |
| `live_locations` | `id` PK, `trip_id` FK, `latitude`, `longitude`, `is_sharing` |

</details>

<details>
<summary><b>All 72 tables, grouped by feature</b></summary>

| Area | Tables |
| --- | --- |
| **Accounts & social** | `users`, `user_sessions`, `user_blocks`, `friend_requests`, `friendships`, `chats`, `chat_messages`, `notifications`, `password_reset_requests`, `support_messages` |
| **Buses & routes** | `buses`, `bus_stops`, `individual_buses`, `bus_photos`, `bus_boardings`, `bus_fare_history`, `bus_crowd_reports`, `route_suggestions`, `route_suggestion_stops` |
| **Trips & fares** | `trips`, `fares`, `travel_preferences` |
| **Favourites & alerts** | `favorite_buses`, `favorite_collections`, `favorite_collection_buses`, `bus_watch_states`, `bus_availability_alerts`, `bus_reminders`, `recently_viewed_buses` |
| **Reviews & ratings** | `reviews`, `review_replies`, `review_reactions`, `ratings` |
| **Wallet & payments** | `wallets`, `wallet_transactions`, `gpay_accounts`, `gpay_transactions`, `offers`, `offer_transactions` |
| **Rewards & promotions** | `reward_settings`, `reward_campaigns`, `reward_audit_logs`, `membership_tiers`, `user_memberships`, `coupons`, `user_coupons`, `coupon_redemptions`, `trip_rewards`, `cashback_transactions`, `referrals` |
| **Ride sharing** | `ride_posts`, `ride_requests`, `ride_messages`, `ride_reviews`, `ride_reports` |
| **Lost & found, complaints** | `lost_found_reports`, `lost_found_conversations`, `lost_found_messages`, `lost_found_message_reactions`, `complaints`, `complaint_evidence`, `complaint_history` |
| **Verification** | `verifications`, `verification_images` |
| **Drivers** | `driver_profiles`, `driver_documents`, `driver_verification_history`, `driver_bus_assignments`, `driver_trips`, `driver_working_statuses`, `driver_status_history`, `live_locations` |

</details>

## Built and tested on a real Android emulator

Every screen was developed with the app running side by side in VS Code and an **Android emulator** (Android 15,
Chrome), here showing the live site's Bus routes page with the *"A new version of SmartCommute is ready"* banner that
appears right after a push to `main` is deployed. `npm run app` (in `frontend/`) opens the emulator, starts the API and
the website, and loads the app in the emulator's Chrome in one step.

<p align="center">
  <img src="screenshots/dev-android-emulator.png" alt="VS Code with the SmartCommute app running in an Android emulator" width="900">
</p>

## Architecture: Model – View – Controller

Both halves of the project follow MVC. The project code lives in two folders, each with its own
`.gitignore`. This README sits in `.github/` so GitHub shows it on the repository's home page.

```
├── .github/
│   └── README.md                This file
├── render.yaml                  Render Blueprint for the API (see Deployment)
├── backend/                     ASP.NET Core MVC API
│   ├── Models/                  M  Database entities (User, Bus, Trip, Wallet, RidePost, SupportMessage…)
│   ├── Services/                M  Business rules and data access: every database query lives here
│   ├── Data/                    M  EF Core DbContext, migrations and seed data (Dhaka bus routes)
│   ├── ViewModels/              V  JSON response shapes and validated request bodies
│   ├── Views/                   V  Razor status page served at "/"
│   ├── Controllers/             C  One per feature: read the request, call a service, return a view model
│   ├── Extensions/                 Auth helpers and request middleware
│   ├── tests/                      xUnit test project
│   └── .gitignore
└── frontend/                    React + Vite web client
    ├── src/
    │   ├── models/              M  API client, sign-in sessions, language (Bangla text loaded on demand),
    │   │                           theme, bus-route cache, validation rules (user.js), per-feature API calls
    │   ├── controllers/         C  Navigation (router.js) and state hooks: useBusRoutes, useFavorites,
    │   │                           useTrips, useUnreadCount, usePolling…
    │   ├── views/               V  App.jsx (the shell; every page except Home loads on demand),
    │   │                           pages/ (one file per page), components/, helpers.js (display formatting)
    │   │   └── styles/             All CSS. index.js lists every stylesheet in order; critical.js is the
    │   │                           first screen's share; full.css (the whole set) follows once it is shown
    │   ├── assets/                 Images (home photos as WebP in three sizes)
    │   └── main.jsx                Entry point: renders the App
    ├── public/                     Static files: favicon, self-hosted fonts, robots.txt, sitemap.xml
    ├── scripts/                    app.mjs — one command: emulator + API + website (npm run app);
    │                               mobile.mjs — connects phones and emulators to the dev servers;
    │                               live.mjs — builds and pushes on save; share.mjs — temporary public link;
    │                               theme-colors.mjs — builds the light/dark/night colour themes
    ├── vercel.json                 Vercel: every path serves the app; long cache for hashed assets and fonts
    └── .gitignore
```

**Rules that keep the layers apart**

- Backend controllers never touch the database: they call a service and return its result as a view model.
  Services return a `ServiceResult` (status, message, value) that the controller turns into the response.
- Frontend models and controllers never import views; models never import controllers. Views read state
  from controllers (hooks) and data from models.
- Tests sit next to the code they test (`*.test.jsx`, `backend/tests/`).

All commands below start from the repository root.

## Getting started

### Requirements

- [Node.js](https://nodejs.org) 18 or newer
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A PostgreSQL database — a free [Neon](https://neon.tech) project works

### 1. Backend

```sh
cd backend
cp appsettings.Local.example.json appsettings.Local.json
```

Fill in `appsettings.Local.json`:

| Setting | Value |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | Your PostgreSQL / Neon connection string |
| `Jwt:Secret` | Any random string of 32+ characters |
| `Admin:Email`, `Admin:Password` | Optional — creates an admin account |

Then run:

```sh
dotnet run
```

The API starts on `http://localhost:3000`. On first start it creates all tables and seeds the bus routes;
migrations are applied automatically on every start.

### 2. Frontend

```sh
cd frontend
npm install
npm run dev
```

Open the address Vite prints (usually `http://localhost:5173`). The frontend calls `http://localhost:3000`
by default; to use another API, set `VITE_API_BASE_URL` in `frontend/.env` (see `.env.example`).

Production build:

```sh
npm run build
npm run preview
```

### 3. See every change on a phone or emulator while coding

**One command (Android emulator):**

```sh
cd frontend
npm run app
```

It opens the Android emulator (or reuses the one already open), starts the API (`dotnet run`) and the website unless
they are already running, connects the emulator to both, and opens the app in the emulator's Chrome. Each saved
change shows up at once. Ctrl+C stops the API and website it started; the emulator stays open. Set `AVD=<name>` for
another emulator and `EMULATOR_SCALE` (for example `0.42`) for its window size.

**A phone over USB**, with the backend running (`dotnet run`):

```sh
cd frontend
npm run dev:mobile   # Vite on 127.0.0.1:5173
npm run mobile       # connects every plugged-in Android phone and running emulator
```

Then open `http://localhost:5173` in the phone's Chrome. This needs
[Android platform-tools](https://developer.android.com/tools/releases/platform-tools) (`adb`) and, on the phone,
**USB debugging** (Settings → About phone → tap *Build number* seven times → Developer options → USB debugging). Run
`npm run mobile` again after re-plugging the phone. Without USB, push to `main` and open the live website link instead.

**Keep the live site in step automatically:** `npm run live` (in `frontend/`) watches `frontend/` and `backend/`. About
15 seconds after you stop saving it builds the website and, only if the build succeeds, commits and pushes to `main`;
Vercel and Render then deploy. The live site checks `/version.json` every minute, so a page already open on a phone
shows *"A new version is ready"* and refreshes when you come back to it.

**Share the dev site without USB:** `npm run share` starts the site on port 5180 behind a temporary
`https://….trycloudflare.com` link (needs `cloudflared`), with live updates and the local API behind `/__api`. Anyone
with the link can use your local site and API while it runs, so keep the link to yourself and stop it with Ctrl+C.

## Tests

399 frontend tests in 50 files (Vitest + Testing Library) and 582 backend tests (xUnit, including integration tests
against PostgreSQL). A few frontend tests walk through several pages; on a heavily loaded machine (an emulator and
browsers running) they can time out in a full run and pass when run on their own.

```sh
# Frontend (Vitest)
cd frontend && npm test

# Backend (xUnit) — unit tests always run; integration tests need a PostgreSQL login that can create databases
cd backend && dotnet test tests/SmartCommute.Tests
```

## Driver registration & verification (F21)

Sign up now starts on **/register**, where a visitor chooses **Register as Commuter** (the existing quick form,
unchanged) or **Register as Driver** (a six-step form with documents). Drivers use the same accounts, JWT sign-in
and BCrypt passwords as everyone else; `/auth/signup` no longer creates driver accounts, so a driver always goes
through verification.

**Workflow:** the driver submits personal, licence, NID, bus and address details plus document photos →
the account is created with `VerificationStatus = PENDING` and `AccountStatus = PENDING_VERIFICATION` and signed in →
admins get a notification → an admin opens **/admin/driver-verification**, starts the review, then approves, rejects
(reason required) or requests resubmission (reason + the items to fix) → the driver is notified and sees the result on
**/driver/status**. A resubmission may only change the items the admin ticked and sends the application back to
`PENDING`. Every decision is stored in `driver_verification_history` (admin, previous and new status, reason, time).
An approved driver opens **/driver/dashboard**; bus operations (`GET /api/driver/assigned-bus`) also need a bus
that an admin assigned (`driver_bus_assignments`). A driver's claimed bus is never assigned automatically.

**Privacy:** licence and NID numbers are encrypted with AES-256-GCM (`DriverVerification:EncryptionKey`) and only
ever shown masked (`••••••1234`); a keyed hash refuses a second application with the same document. Document images
are checked (JPEG/PNG/WebP by their real bytes, size limit), saved with random names in
`App_Data/driver-documents` (outside `wwwroot`), and streamed only to admins with `Cache-Control: no-store`.

| Method | Path | Who |
| --- | --- | --- |
| GET | `/api/driver-registration/options` | anyone |
| POST | `/api/driver-registration/register` | anyone (rate limited) |
| GET | `/api/driver-registration/status`, `/my-profile` | the driver |
| PUT | `/api/driver-registration/update` (phone, emergency contact) | the driver |
| POST | `/api/driver-registration/resubmit` | the driver, while resubmission is required |
| GET | `/api/driver/dashboard` | approved driver |
| GET | `/api/driver/assigned-bus` | approved driver with a bus assignment |
| GET | `/api/admin/drivers` (`search`, `status`, `from`, `to`, `sort`, `page`, `pageSize`), `/statistics`, `/{driverId}` | admin |
| GET | `/api/admin/drivers/{driverId}/documents/{license_front\|license_back\|nid_front\|nid_back\|profile_photo}` | admin |
| PUT | `/api/admin/drivers/{driverId}/start-review`, `/approve`, `/reject`, `/request-resubmission` | admin |
| PUT | `/api/admin/drivers/{driverId}/assign-bus`, `/assignments/{assignmentId}/end` | admin |

Settings (`DriverVerification` in `appsettings.json`): `MaxImageBytes`, `StoragePath`, `EncryptionKey`,
`NidPattern`, `LicensePattern`, `MinimumAge`, `RegistrationsPerWindow`. Set `EncryptionKey` before drivers
register and keep it: without it a key is derived from `Jwt:Secret`, and changing either later makes stored
numbers unreadable.

## Driver dashboard & trip management (F22)

A verified driver signs in and lands on **/driver/dashboard**, a console with a sidebar: Dashboard, My Assigned Bus
(`/driver/bus`), Today's Schedule (`/driver/schedule`), Upcoming Trips (`/driver/upcoming-trips`), Manage Trips
(`/driver/trips`, details at `/driver/trips/{id}`), Trip History (`/driver/trip-history`), Assigned Routes
(`/driver/routes`, with the route on the map), Working Status (`/driver/working-status`) and Performance & Statistics
(`/driver/statistics`). Drivers who are not approved see their verification status instead. Every time is shown in
Dhaka time.

**Data model.** A `driver_trips` row is one scheduled run of a Dhaka route by one driver; it is both the duty
schedule entry and the trip (`SCHEDULED → IN_PROGRESS → COMPLETED`, or `CANCELLED` / `MISSED`). Routes are the existing
`buses` rows with their stops and vehicles are the existing `individual_buses`; `driver_bus_assignments` (F21) gained an
optional vehicle. `driver_working_statuses` holds each driver's current status and `driver_status_history` every
change. The commuter trip (F05, `trips`) is a passenger's ride and is untouched: the two are different journeys.

**Rules.** A trip can be started from 30 minutes before its departure until 60 minutes after, only by its own driver,
only with an active assignment to its bus, only from Available or On Duty, and never while another trip is in progress
(also a unique index). Start and complete are single transactions with row versioning, so double clicks and parallel
requests cannot both succeed. Starting sets On Trip; completing records the duration and sets On Duty (more trips today)
or Available. On Trip cannot be chosen by hand, and nothing can be changed during a trip. A scheduled trip not started
60 minutes after departure becomes Missed (background job, also checked on every read); drivers get a reminder 30
minutes before. Ending an assignment cancels the driver's future trips on that bus.

**Admins** use **/admin/driver-operations**: approved drivers with their working status and today's progress, bus and
vehicle assignment, and scheduling. A new trip is refused unless the driver is approved, the bus is assigned to them,
the route exists with stops, the vehicle is active and on that route, and neither the driver nor the vehicle already
has a trip at that time (checked under a PostgreSQL advisory lock). Future trips can be edited or cancelled (with a
reason), and past unstarted trips marked missed. Drivers are notified of new, changed and cancelled trips, of bus
assignments and of completed trips.

| Method | Path | Who |
| --- | --- | --- |
| GET | `/api/driver/dashboard`, `/assigned-bus`, `/routes`, `/routes/{routeId}` | approved driver |
| GET | `/api/driver/schedule/today`, `/schedule/upcoming`, `/schedule/history`, `/schedule/{id}` | approved driver |
| GET | `/api/driver/trips` (`date`, `from`, `to`, `status`, `search`, `sort`, `page`), `/trips/history`, `/trips/upcoming` (`range=today\|tomorrow\|week` or `from`/`to`), `/trips/{id}` | approved driver |
| POST | `/api/driver/trips/{id}/start`, `/trips/{id}/complete` | approved driver (own trips only) |
| GET / PUT | `/api/driver/working-status` (`{ "status": "BREAK", "reason": "…" }`) | approved driver |
| GET | `/api/driver/statistics`, `/statistics/weekly`, `/statistics/monthly` | approved driver |
| GET | `/api/admin/driver-operations`, `/driver-operations/{driverId}/status-history`, `/buses/{busId}/vehicles` | admin |
| GET / POST | `/api/admin/driver-schedules` (`{ driverId, busId, individualBusId?, date, departureTime, arrivalTime, direction, notes? }`) | admin |
| GET / PUT / DELETE | `/api/admin/driver-schedules/{id}` (DELETE cancels, body `{ "reason": "…" }`); POST `/{id}/mark-missed` | admin |
| POST / PUT / DELETE | `/api/admin/driver-assignments`, `/driver-assignments/{id}` | admin |

Settings (`DriverTrips` in `appsettings.json`): `StartWindowMinutesBefore`, `MissedAfterMinutes`,
`ReminderMinutesBefore`, `LifecycleEnabled`, `LifecycleIntervalSeconds`. No new secrets.

## Driver live location & bus tracking (F23)

**Drivers** get a **Live Bus Location** card on `/driver/dashboard`. With a trip in progress (F22), "Start Live
Location" asks the server first (approved driver, trip in progress, bus actively assigned), then the browser asks for
GPS permission. The phone's position is sent about every 8 seconds, sooner after 30 m of movement, and repeated every
10 seconds while standing still. Sharing keeps running while the driver moves around the app, and stops on "Stop Live
Location", on sign-out, when the page is closed (keepalive request), or when the trip is completed (the server ends it in
the same transaction and the next update is refused). Permission denied, GPS unavailable, timeouts, no internet and
server errors are shown on the card.

**Commuters** open **/live-tracking** (More → Live bus tracking): search by bus name, route or registration number,
pick a bus, and follow it on the Leaflet/OpenStreetMap map with its route line and stops. The marker glides to each new
position (no page reload); Follow and Centre keep it in view. A progress card shows the current location (at a stop or
between two), the next stop, the percentage done, kilometres and stops left. Progress is computed from the route's
own stops: the bus is projected onto the straight lines between consecutive stops, so it is labelled as an estimate.

**Freshness** (configurable): updated within 15 s = **Live**, within 60 s = **Delayed**, older = **Location unavailable**
(last known location, with a warning and the exact time). Once sharing stops, no position is shown at all.

**Data:** one `live_locations` row per trip (unique `trip_id`), updated in place with the latest fix, linked to the
existing driver, route (`buses`), vehicle (`individual_buses`) and trip (`driver_trips`). Coordinates must be inside the
Dhaka box and reasonably accurate; updates are rate limited (40/min per driver). Commuters never see the driver's name,
phone or id. Real-time delivery is polling (map every 5 s, list every 8 s, paused in background tabs); the active list
is served from a 2-second shared cache, so many commuters following the same bus cost one database read.

| Method | Path | Who |
| --- | --- | --- |
| GET | `/api/live-location/me` | approved driver |
| POST | `/api/live-location/start`, `/stop` | approved driver with a trip in progress |
| POST | `/api/live-location/update` (`{ latitude, longitude, accuracy, speed, heading }`, speed km/h) | the sharing driver |
| GET | `/api/live-location/active` (`?search=`) | signed-in users |
| GET | `/api/live-location/bus/{busId}` and `/bus/{busId}/progress` (`busId` = route or vehicle id, `?session=` for one bus) | signed-in users |

Settings (`LiveLocation` in `appsettings.json`): `LiveSeconds`, `DelayedSeconds`, `ActiveListMinutes`,
`MinUpdateIntervalSeconds`, `MaxAccuracyMeters`, `CacheSeconds`, and the Dhaka bounds (`MinLatitude`…`MaxLongitude`).
Browsers only give GPS on secure pages: `http://localhost` works for development; deploy over HTTPS.

## Development notes

- **Database changes:** after editing a model, run
  `dotnet tool restore` and `dotnet ef migrations add <Name> -o Data/Migrations` inside `backend/`.
- **Colours:** stylesheet colours are turned into theme variables by
  `node scripts/theme-colors.mjs` (run inside `frontend/`). Re-run it after adding CSS.
- **Stylesheets:** components and pages do not import their own CSS. A new stylesheet goes in
  `frontend/src/views/styles/index.js` and in `full.css` (same place in the list), and also in `critical.js` if the
  home page or app shell needs it. The order matters: the theme overrides in `aurora.css` and `app-feel.css` come
  after the page styles.
- **Dark and night contrast:** `contrast.css` (loaded last) gives the dark themes four distinct layers — page, panel,
  tint, raised — by re-pointing the shared colour tokens (`theme.css` is generated, so it is not edited), and makes
  boxed fields and dark buttons stand out. `src/views/contrastGuard.js` then checks the page as it is drawn: every
  element with its own background and no visible border gets a thin edge (`cx-edge`, all themes), and in the dark
  themes one too close in colour to what is behind it also gets a lighter fill (`cx-lift`). New content (pages,
  dialogs, menus) is checked as it appears. Add the class `cx-noedge` to an element that should not get an edge.
- **Ending a trip** answers as soon as the trip, fare and gems are saved; the reward engine (cashback, first-trip and
  referral rewards, membership) runs right after in the background, and the catch-up job gives any reward that
  failed. With a far-away database (each query a few hundred ms) this removes about 20 queries from the wait.
- **Performance:** check the live home page with Lighthouse (Chrome DevTools → Lighthouse) after visual changes. Things
  that cost the most were full-screen animations or filters, work done during the first render, and anything
  downloaded before the first screen that it does not need.
- **Rewards and fares** (gems per trip, welcome offers, fare per km, GPay starting balance) are set in the
  `Rewards` section of `backend/appsettings.json`.
- **Uploads:** verification images are saved under `backend/wwwroot/uploads`. Use cloud storage in
  production if the host's disk is wiped on deploy.
- **Secrets:** `appsettings.Local.json` and `.env` files are git-ignored. Never put real secrets in
  `appsettings.json`.

## Deployment

The live site is the website on **Vercel**, the API on **Render** and the database on **Neon**. Both hosts deploy from
GitHub: pushing to `main` updates the live site.

```
git push origin main
   ├─► Vercel builds frontend/          → https://smartcommute-dhaka.vercel.app
   └─► Render builds backend/Dockerfile → https://smartcommute-dhaka-api.onrender.com  (applies migrations on start)
```

### API on Render

The API is the `smartcommute-dhaka-api` web service in the Render project **Bus_find** (environment *Production*):
Docker from `backend/Dockerfile` (root directory `backend`), Singapore, free plan, health check `/health`, auto-deploy
on every push to `main`. Render passes the port in `PORT`, which the app listens on. Migrations are applied when the
service starts.

`render.yaml` describes the same service as a Render Blueprint, for setting it up again (**New → Blueprint**, pick
this repository and enter the values Render asks for).

| Environment variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The Neon connection string (entered in Render) |
| `Jwt__Secret` | A long random secret (set in Render) |
| `DriverVerification__EncryptionKey` | Base64 of 32 random bytes (set in Render) — keep it once drivers have registered; changing it makes stored licence and NID numbers unreadable |
| `Admin__Email`, `Admin__Password` | The admin account (entered in Render) |
| `GoogleMaps__ServerApiKey` | Optional, for road distances |
| `Cors__AllowedOrigins__0` | `https://smartcommute-dhaka.vercel.app` (set in `render.yaml`) |

### Website on Vercel

The Vercel project `smartcommute-dhaka` uses **Root Directory** `frontend` (Vite preset, `npm run build`, output
`dist`) and is connected to this repository. Set `VITE_API_BASE_URL` to `https://smartcommute-dhaka-api.onrender.com`
for Production and Preview (and `VITE_GOOGLE_MAPS_API_KEY` / `VITE_GOOGLE_MAPS_MAP_ID` if the maps need them).
`frontend/vercel.json` sends every path to `index.html`, so pages such as `/route-suggestions` open directly, and
caches `/assets/*` (file names carry a content hash) for a year and `/fonts/*` for 30 days.

### Things to know

- **Same database:** a local backend pointed at the same Neon database shares its data with the live site and applies
  new migrations to it on start. Use a separate Neon branch for local development to keep them apart.
- **Uploads:** pictures (complaint evidence, suggestion photos, verification and driver documents, bus photos) are saved
  on the server's disk, which Render's free plan wipes on every deploy. Add a persistent disk or cloud storage to keep
  them.
- **Sign-in tokens:** a new `Jwt__Secret` signs everyone out once.

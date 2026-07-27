# AdminLTE 4 — Fincheck PME assets

Local UI assets for the Blazor frontend (`Fincheck.Web`). Prefer these files over CDN in production.

## Installed versions

| Package | Version | Source |
|---------|---------|--------|
| **AdminLTE** | **4.1.0** | `npm install admin-lte@4` |
| Bootstrap | 5.3.8 | peer of AdminLTE 4 (`npm`) |
| @popperjs/core | 2.11.8 | peer of Bootstrap 5 |
| Bootstrap Icons | 1.13.1 | `npm install bootstrap-icons` |

Managed via `src/Fincheck.Web/package.json` / `package-lock.json`. After `npm install`, re-copy dist files into `wwwroot` (see below).

## Local file layout

```
wwwroot/
  lib/
    adminlte/
      css/
        adminlte.min.css          ← use in production
        adminlte.min.css.map
        adminlte.css               ← debug
        adminlte.css.map
      js/
        adminlte.min.js           ← use in production
        adminlte.min.js.map
        adminlte.js
        adminlte.js.map
      README.md                   ← this file
    bootstrap/
      dist/css/bootstrap.min.css  ← synced from npm 5.3.8
      dist/js/bootstrap.bundle.min.js  ← includes Popper
    bootstrap-icons/
      bootstrap-icons.min.css
      fonts/
        bootstrap-icons.woff2
        bootstrap-icons.woff
    popper/
      popper.min.js               ← only if not using bootstrap.bundle
  css/
    fincheck.css                  ← Fincheck brand overrides (teal/navy)
```

## How to reference in Blazor layout (`Components/App.razor`)

Order matters: Bootstrap → AdminLTE → Bootstrap Icons → Fincheck overrides. Scripts at end of `<body>`.

```html
<head>
    <!-- ... -->
    <link rel="stylesheet" href="@Assets["lib/bootstrap/dist/css/bootstrap.min.css"]" />
    <link rel="stylesheet" href="@Assets["lib/adminlte/css/adminlte.min.css"]" />
    <link rel="stylesheet" href="@Assets["lib/bootstrap-icons/bootstrap-icons.min.css"]" />
    <link rel="stylesheet" href="@Assets["css/fincheck.css"]" />
    <!-- existing app.css / scoped styles as needed -->
</head>
<body class="layout-fixed sidebar-expand-lg bg-body-tertiary">
    <Routes />
    <script src="@Assets["lib/bootstrap/dist/js/bootstrap.bundle.min.js"]"></script>
    <script src="@Assets["lib/adminlte/js/adminlte.min.js"]"></script>
    <script src="_framework/blazor.web.js"></script>
</body>
```

Without Blazor `Assets` fingerprinting, use plain paths:

- `/lib/bootstrap/dist/css/bootstrap.min.css`
- `/lib/adminlte/css/adminlte.min.css`
- `/lib/bootstrap-icons/bootstrap-icons.min.css`
- `/css/fincheck.css`
- `/lib/bootstrap/dist/js/bootstrap.bundle.min.js`
- `/lib/adminlte/js/adminlte.min.js`

**Note:** `bootstrap.bundle.min.js` already includes Popper. Do not also load `lib/popper/popper.min.js` unless you switch to non-bundle `bootstrap.min.js`.

## CDN fallbacks (dev / emergency only)

```html
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/css/bootstrap.min.css" />
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/admin-lte@4.1.0/dist/css/adminlte.min.css" />
<link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/bootstrap-icons@1.13.1/font/bootstrap-icons.min.css" />

<script src="https://cdn.jsdelivr.net/npm/bootstrap@5.3.8/dist/js/bootstrap.bundle.min.js"></script>
<script src="https://cdn.jsdelivr.net/npm/admin-lte@4.1.0/dist/js/adminlte.min.js"></script>
```

## Refresh assets from npm

```powershell
cd src\Fincheck.Web
npm install
npm run copy-assets
```

(`scripts/copy-assets.js` copies AdminLTE, Bootstrap, Bootstrap Icons, and Popper into `wwwroot`.)

## Scope of this setup

Assets and brand CSS only. Blazor pages/layouts are **not** rewritten yet — wire the links above when integrating the AdminLTE shell.

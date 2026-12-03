# Hosting the website on Azure

The website is the API and the Angular app together: the API serves the app from `wwwroot`, so there's a single App Service and a single address. Data lives in Azure Database for PostgreSQL. A GitHub Actions workflow (`.github/workflows/deploy-web.yml`) builds and deploys it on every push to `main`.

```
Browser ──HTTPS──▶ App Service (Linux, .NET 10)  ──▶  PostgreSQL Flexible Server
                   API + Angular app                  database: expense_tracker
```

Use the **same region** for everything below; it's faster and avoids data-transfer charges.

## 1. Resource group

Azure portal → **Resource groups** → **Create**. Name it e.g. `expense-tracker`, pick a region near your users.

## 2. PostgreSQL database

Portal → **Create a resource** → **Azure Database for PostgreSQL – Flexible Server**.

- **Basics**
  - Resource group: `expense-tracker`
  - Server name: e.g. `expense-tracker-db` (becomes `expense-tracker-db.postgres.database.azure.com`)
  - Region: same as the resource group
  - PostgreSQL version: the newest offered
  - Workload type: **Development**, then **Configure server** → **Burstable, B1ms** (the cheapest; new accounts usually get 12 months free)
  - Authentication: **PostgreSQL authentication only**. Choose an admin username and a strong password, and keep them somewhere safe (a password manager).
- **Networking**
  - Connectivity method: **Public access**
  - Tick **Allow public access from any Azure service within Azure to this server**
  - Optional: **Add current client IP address** if you want to connect from your PC with a tool like pgAdmin.

Create it (takes a few minutes). Then open the server → **Databases** → **Add** → name `expense_tracker`.

## 3. App Service

Portal → **Create a resource** → **Web App**.

- **Basics**
  - Resource group: `expense-tracker`
  - Name: e.g. `expense-tracker-andrew`. This is your **app name** (needed later).
  - Publish: **Code**
  - Runtime stack: **.NET 10 (LTS)**
  - Operating system: **Linux**
  - Region: same as the database
  - Pricing plan: **Free F1** to try it out (sleeps when idle, daily CPU limit), or **Basic B1** for real users.
- Leave the other tabs as they are (deployment is set up from GitHub below) and create it.

### Settings

Open the web app → **Settings** → **Environment variables** → **App settings** → add these two, then **Apply**:

| Name | Value |
| --- | --- |
| `ConnectionStrings__Default` | `Host=expense-tracker-db.postgres.database.azure.com;Port=5432;Database=expense_tracker;Username=<admin user>;Password=<admin password>;Ssl Mode=Require` |
| `Jwt__Key` | a new random secret (below) |

Generate the `Jwt__Key` value in PowerShell and paste the output (don't reuse it anywhere else):

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

The app refuses to start without its own `Jwt__Key`, because the one in `appsettings.json` is public.

Then **Settings** → **Configuration** → **General settings**:

- **HTTPS Only**: On
- **Always On**: On (Basic B1 and up only)
- **SCM Basic Auth Publishing Credentials**: On (lets GitHub deploy with a publish profile)

**Save**. Optionally, **Monitoring** → **Health check** → path `/api/health`.

## 4. Connect GitHub

1. Web app → **Overview** → **Download publish profile**. This file is a password; don't commit it or share it.
2. GitHub → your repository → **Settings** → **Secrets and variables** → **Actions**:
   - **Secrets** tab → **New repository secret**: name `AZURE_WEBAPP_PUBLISH_PROFILE`, value: the whole contents of the downloaded file.
   - **Variables** tab → **New repository variable**: name `AZURE_WEBAPP_NAME`, value: your app name.
3. Delete the downloaded publish profile from your PC.

## 5. Deploy

Push to `main`, or GitHub → **Actions** → **Deploy website to Azure** → **Run workflow**. When it finishes, open the address shown on the web app's **Overview** page (**Default domain**).

The first start creates the tables in `expense_tracker`. Later deploys apply any new migrations automatically, keeping existing data.

## Troubleshooting

- **Site shows an error or won't start:** web app → **Monitoring** → **Log stream**, then reload the site. Common causes: a typo in `ConnectionStrings__Default`, or the database's networking setting from step 2 not ticked.
- **Deploy fails with 401:** SCM Basic Auth Publishing Credentials is off, or the publish profile is out of date (download it again and update the secret).
- **"Too many attempts":** sign-in, sign-up and password changes are limited to 10 a minute per IP address.
- **"Too many wrong passwords":** after 10 wrong passwords in a row, that account's sign-in pauses for 15 minutes.

Once the site is running, work through [the security checklist](security-checklist.md).

## Costs

Roughly, on pay-as-you-go: App Service F1 is free, B1 about $13/month; PostgreSQL B1ms about $15–20/month including storage (often free for the first 12 months on a new account). Check the [Azure pricing calculator](https://azure.microsoft.com/pricing/calculator/) for your region, and consider a **budget alert** (Cost Management → Budgets).

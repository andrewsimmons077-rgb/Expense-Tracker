# Security checklist for the hosted site

The code already handles the app-level protections (listed at the end). These are the settings that live in Azure and GitHub, which only you can change. Work through them once, then glance over them every few months.

## Azure: database

1. **Only let the website reach the database.** The "Allow public access from any Azure service" box lets servers belonging to *any* Azure customer try to log in, not just yours.
   - Web app → **Networking** → **Outbound addresses**: copy the list of IP addresses.
   - PostgreSQL server → **Settings** → **Networking**: add a firewall rule for each of those addresses (start and end IP the same), **untick** "Allow public access from any Azure service", and **Save**.
   - Then open the site and sign in to check it still works. If it shows an error, the Log stream will say the connection was refused: re-check the addresses.
   - If you later change the App Service pricing plan, the outbound addresses can change; repeat this step.
   - Remove any "client IP" rule you added for your own PC unless you still use it.
2. **Keep encryption on.** PostgreSQL server → **Server parameters** → `require_secure_transport` should be **ON** (the default). The connection string already uses `Ssl Mode=Require`.
3. **Backups.** PostgreSQL server → **Backup and restore**: automatic backups are on by default (7 days). Raise the retention if you like (up to 35 days), and note that **Restore** is how you'd recover from deleted or damaged data.
4. **Strong admin password.** Long and random, stored only in a password manager and in the `ConnectionStrings__Default` app setting. To change it: **Settings** → **Reset password** on the server, then update the app setting.

## Azure: web app

5. **Settings → Configuration → General settings**
   - **HTTPS Only**: On
   - **Minimum inbound TLS version**: 1.2 or higher
   - **FTP state** / **FTP Basic Auth Publishing Credentials**: Disabled / Off (nothing uses FTP)
   - **SCM Basic Auth Publishing Credentials**: leave On (the GitHub deploy uses it)
6. **App settings** hold the only copies of the secrets (`ConnectionStrings__Default`, `Jwt__Key`). Never put them in the repository or in chat.
   - Changing `Jwt__Key` signs everyone out, which is the right move if you ever suspect it leaked.
7. **Publish profile**: make sure the downloaded `.PublishSettings` file is deleted from your PC (check Downloads). If it was ever shared, web app → **Overview** → **Reset publish profile**, then update the GitHub secret.
8. **Logs**: web app → **Monitoring** → **App Service logs** → Application logging (Filesystem), retention a few days. Useful for spotting attacks and errors.
9. **Microsoft Defender for Cloud** (free tier) → **Recommendations** lists any remaining weak settings for your resources.

## Accounts

10. **Two-factor sign-in** on your Microsoft (Azure) account and your GitHub account. Whoever controls either one controls the site and its data.
11. **Budget alert**: Cost Management → Budgets, so unexpected usage (including abuse) gets noticed.

## GitHub repository

12. **Settings → Code security**: turn on **Dependabot alerts**, **Dependabot security updates**, and **Secret scanning** (with push protection). The `.github/dependabot.yml` file in this repository sets up the weekly update checks.
13. **Settings → Secrets and variables → Actions**: only `AZURE_WEBAPP_PUBLISH_PROFILE` should be a secret. Don't add other people as collaborators unless you trust them with the site.

## Already handled in the code

- Every request for data only ever returns or changes the signed-in user's own records.
- Passwords are stored as salted hashes. After 10 wrong passwords in a row, sign-in to that account pauses for 15 minutes. Each IP address also gets at most 10 sign-in, sign-up or password-change attempts a minute.
- Signing in takes the same time whether or not the email has an account, so the timing can't be used to find out who uses the site.
- Changing your password signs out every other device. Profile → **Sign out other devices** does the same without a password change.
- HTTPS only (HSTS). A Content-Security-Policy stops injected scripts from running or sending data anywhere except this site and GitHub's release API. Headers also block framing (clickjacking) and MIME sniffing.
- Input is validated (lengths, amounts, dates, allowed values), and request bodies are capped at 1 MB.
- The app refuses to start without its own secret `Jwt__Key`.

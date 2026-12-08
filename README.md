# Landing zone uploader (proof of concept)

A small web app that lets signed-in staff upload files into Data Lake storage in an
Azure landing zone. Sign-in is Microsoft Entra ID (DAC Tenant). App roles decide
who can upload where.. #TODO integrate with DAM. The app reaches storage with a managed identity over private
endpoints. There are no keys, connection strings or secrets anywhere. No alarms / no suprises.

```
 Browser (on the corporate network / VPN)
   │  1. sign in with Entra (MSAL, redirect)
   │  2. HTTPS + bearer token
   ▼
 Container Apps environment  (internal load balancer, vended subnet)
   └─ ca-lzupload-poc  (.NET 10 API + React SPA in one container)
        │  managed identity, Storage Blob Data Contributor
        ▼  private endpoints (blob + dfs)
 Data Lake Gen2 account(s)  →  <file system>/<prefix>/yyyy/MM/dd/HHmmss-<id>-<name>
```

What it does:

- Lists only the **destinations** the user has a role for. A destination is one storage account, file system and folder.
- **Streams** each upload straight to storage (nothing is buffered beyond 4 KB).
- Checks the **file type twice**: by extension against the destination's allow-list, and by content against the file's first bytes. A renamed `.exe` is refused.
- Enforces a **per-destination size limit** while streaming. Oversized or interrupted uploads are deleted, not left half-written.
- Never overwrites. Each file gets a unique, date-partitioned path, plus metadata: the uploader's object ID, the original name and a SHA-256 hash.
- Shows the user a receipt (path and SHA-256) and the recent files in each destination.

## Repository layout

| Path | What |
|---|---|
| `src/Uploader.Api` | .NET 10 minimal API: auth, destinations, streaming upload, serves the SPA |
| `tests/Uploader.Api.Tests` | xUnit tests for validation, paths, streams and the upload service |
| `client` | React + Vite + MSAL front end |
| `Dockerfile` | Single image: builds the SPA, publishes the API, runs as non-root on :8080 |
| `infra/terraform` | Container Apps environment and app, identity, storage, private endpoints, DNS |
| `.github/workflows` | Test on GitHub-hosted runners; build, push and apply on a self-hosted runner in the VNet |

## 1. Entra app registration

One registration acts as both the SPA and the API.

1. **App registrations → New registration**. Name it e.g. *LZ Uploader*. Choose **single tenant**.
2. **Authentication → Add a platform → Single-page application**. Add these redirect URIs:
   - `http://localhost:5173/` (local development)
   - `https://<app_url>/`, once Terraform has output it
3. **Expose an API**:
   - Set the Application ID URI to `api://<client-id>`.
   - Add a scope called `access_as_user` ("Admins and users").
4. On the same page, **Add a client application**. Enter the registration's *own* client ID and tick the scope. This stops users seeing a consent prompt.
5. **App roles → Create app role**. Create one role per destination role, e.g. `Upload.Finance`, with allowed member types *Users/Groups*.
6. **Enterprise applications → LZ Uploader**:
   - Under **Properties**, set *Assignment required* to **Yes**.
   - Under **Users and groups**, assign groups to the roles. Assigning groups to roles needs Entra ID P1 or above.

The app needs no client secret, because it only validates tokens.

## 2. Run locally

Prerequisites: .NET 10 SDK, Node 22, Azure CLI.

You need a **sandbox** Data Lake account (hierarchical namespace on) that your laptop can reach. Either allow your IP on it, or be on the VPN if it only has private endpoints. Give *your own* user **Storage Blob Data Contributor** on it. Locally the app signs in to storage as you, through `az login`.

```bash
az login
cp src/Uploader.Api/appsettings.Development.example.json src/Uploader.Api/appsettings.Development.json
# edit: TenantId, ClientId, AccountName, and a RequiredRole you've assigned to yourself

dotnet run --project src/Uploader.Api        # API on http://localhost:5080
cd client && npm ci && npm run dev           # SPA on http://localhost:5173 (proxies /api)
```

Tests: `dotnet test`.

## 3. Deploy into the landing zone

### Ask the platform team for

- [ ] The **vended subscription** (Corp management group), which provides the Key Vault, container registry and Log Analytics workspace. The app doesn't use the Key Vault yet, because it has no secrets.
- [ ] A **Container Apps subnet**: /27 or larger, delegated to `Microsoft.App/environments`, otherwise empty.
- [ ] A **private endpoint subnet**.
- [ ] **Private DNS**:
  - the `privatelink.blob` and `privatelink.dfs` zones, normally wired up by CAF's DeployIfNotExists policy;
  - resolution for the app's own zone: Terraform creates it and links it to `app_dns_zone_vnet_ids`. If the platform team owns hub DNS, they may need to make that link or add a forwarder.
- [ ] **Firewall egress** from the Container Apps subnet to `login.microsoftonline.com`. The API fetches Entra's signing keys from there to validate tokens.
- [ ] A **self-hosted GitHub runner** inside the network, with Docker, the Azure CLI and Terraform.
- [ ] A **deployment identity** with a GitHub OIDC federated credential, holding:
  - Contributor on the app subscription;
  - Role Based Access Control Administrator, to create the managed identity's role assignments;
  - AcrPush on the vended registry, plus permission to grant AcrPull there. Otherwise set `assign_acr_pull = false` and ask the platform team to grant it.
- [ ] Whether the Container Apps **managed infrastructure resource group** will trip any tagging policy. Container Apps creates it and you can't tag it.

### Then

1. Fill in `infra/terraform/envs/poc.tfvars` from the vending outputs. It holds IDs and names only, so it's safe to commit.
2. Set these GitHub **variables** (not secrets) on a `poc` environment:
   - `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`
   - `ACR_NAME`
   - `TFSTATE_RESOURCE_GROUP`, `TFSTATE_STORAGE_ACCOUNT`
3. Push to `main`. The pipeline tests, then builds and pushes the image, then runs `terraform apply`.
4. Add the `app_url` output (with a trailing `/`) to the app registration's SPA redirect URIs.

To deploy by hand instead: build and push the image first, then
`terraform init -backend-config=backend.hcl` and
`terraform apply -var-file=envs/poc.tfvars -var image_tag=<tag>`.

### Writing to existing data landing zone accounts

Add each account's ID to `existing_storage_account_ids`, and set `account_name` on the destinations that use it. The app identity gets Storage Blob Data Contributor on each account. Those accounts must already have blob and dfs private endpoints that the Container Apps subnet can reach. Set `create_storage_account = false` if you don't want the PoC account at all.

## Configuration reference

Destinations live under `Uploader:Destinations`. In Azure they're set as environment variables generated from the Terraform `destinations` variable. Bad config stops the app at start-up with a clear message.

| Field | Meaning |
|---|---|
| `Id` | URL-safe id, e.g. `finance-raw` |
| `DisplayName`, `Description` | Shown to users |
| `AccountName` | Data Lake account (hierarchical namespace enabled) |
| `FileSystem` | Container / file system |
| `PathPrefix` | Folder; files land in `<prefix>/yyyy/MM/dd/` |
| `RequiredRole` | Entra app role needed to see and use it |
| `AllowedExtensions` | Any of: csv, tsv, txt, json, xlsx, zip, gz, parquet, pdf |
| `MaxSizeMb` | Per-file limit (1–4096) |

To support another file type, add a rule to `src/Uploader.Api/Uploads/FileRules.cs`.

## Limits and sensible next steps

- **Large files.** Each upload is a single HTTP request, and Container Apps ingress times out long-running requests (check the current limit). Hundreds of MB over a decent link is fine. Multi-GB files need chunked or resumable uploads.
- **Malware scanning.** Turn on Defender for Storage malware scanning on the target accounts, and quarantine anything it flags before it moves downstream.
- **Downstream.** An Event Grid `BlobCreated` subscription on the file system can trigger Data Factory, Fabric or Synapse ingestion. The metadata (`uploadedby`, `sha256`) travels with each file.
- **Audit.** App logs (one structured line per upload) go to the vended Log Analytics workspace. Add storage diagnostic settings for a storage-side record.
- **Restrictive CSP.** The API sends a strict Content Security Policy. If you add third-party scripts or fonts, update it in `Program.cs`.

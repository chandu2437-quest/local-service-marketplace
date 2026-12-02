# ADR 0007: Preview deployment on Azure App Service

Status: accepted (2026-11-30)

## Decision
- The preview runs as the **Staging** environment so it may load the fictional sample data
  (Production refuses it). It uses Azure's default host names until a domain is chosen.
- Everything is in one resource group (`marketplace-rg`; apps and database in West US 3,
  the nearest region where the subscription could create both) and shares
  nothing with other projects in the subscription. `infra/azure/deploy.sh` creates and
  updates it: container registry, one Linux App Service plan (B1) hosting the web app and
  the API as containers, Azure SQL Database (Basic) and the email service.
  App Service was chosen because the subscription allows a single Container Apps
  environment and another project owns it.
- Every merge to `main` deploys: after CI passes, a GitHub Actions job runs the script,
  signed in to Azure through OpenID Connect as a managed identity (`marketplace-deploy-id`)
  that trusts only this repository's `main` branch and is limited to the resource group.
  No Azure password is stored in GitHub.
- Images are built from `infra/docker/*.Dockerfile` by whoever runs the script (the GitHub
  runner, or a developer's machine), pushed to the registry and pulled with a managed identity; the registry has no admin password.
- The API accepts requests only from the web app's outbound addresses (access restriction).
- The API migrates the database and loads the sample data when it starts
  (`Database:MigrateOnStartup`), which is safe while it runs as a single instance.
- Email is delivered by Azure Communication Services from an Azure-managed sender address
  (`Email:Provider = AzureCommunicationServices`). The sandbox adapter stays the default
  for local development and tests.
- Values that differ per deployment (URLs, sender address) and secrets are supplied as
  App Service settings by the script; committed settings files keep placeholders. The
  script generates secrets and never prints them. The SQL admin password is rotated on
  each deploy; the token signing key and session key are kept.
- The first admin is appointed from the command line (`deploy.sh grant-role EMAIL Admin`)
  after that person signs up. Further roles are managed in the admin area.

## Consequences
- The plan is always on (no scale to zero): a fixed monthly cost, no cold starts.
- The Azure-managed sender address has low sending limits and cannot be branded. Move to
  a verified custom domain once one exists.
- The API reaches SQL with a SQL login over the "allow Azure services" firewall rule, and
  secrets are plain App Service settings. Before real users: managed identity for SQL,
  Key Vault references and private networking.
- Outbound addresses are shared with other App Service customers in the region, so the
  access restriction narrows who can reach the API but is not a private network.
- The API sees every request as coming from the web server, so its per-address rate
  limits are shared by all visitors. Forwarding the client address is still open.
- Before running more than one API instance, move migrations out of startup.
- Production needs its own deployment (own settings, no sample data) when the pilot nears.

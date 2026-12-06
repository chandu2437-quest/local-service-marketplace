#!/usr/bin/env bash
# Deploys the marketplace to Azure App Service (Linux containers) as a Staging preview.
#
#   infra/azure/deploy.sh                         create or update everything and roll out the current commit
#   infra/azure/deploy.sh grant-role EMAIL ROLE   give a signed-up user a platform role (None|Support|Admin)
#   infra/azure/deploy.sh use-stripe              take payments through Stripe in test mode (asks for the two secrets)
#   infra/azure/deploy.sh use-sandbox             go back to the sandbox processor
#
# GitHub runs this on every merge to main (.github/workflows/ci.yml, job "deploy").
#
# Needs: az (signed in), git, openssl, docker; grant-role also needs the .NET SDK and curl.
# Everything lives in one resource group, so `az group delete -n marketplace-rg` removes
# the whole deployment. Secrets are generated here, stored only as App Service settings
# and never printed.
set -euo pipefail

RG="${MARKETPLACE_RG:-marketplace-rg}"
# Regions are limited by what the subscription may create: West US 3 has App Service quota.
LOCATION="${MARKETPLACE_LOCATION:-westus3}"
SQL_LOCATION="${MARKETPLACE_SQL_LOCATION:-$LOCATION}"
APP_ENV="staging"                 # web settings file (apps/web/config/environments)
ASPNETCORE_ENV="Staging"          # API settings file (appsettings.Staging.json)

SUFFIX="$(az account show --query id -o tsv | shasum | cut -c1-8)"   # stable per subscription
ACR="marketplace${SUFFIX}"
IDENTITY="marketplace-apps-id"
PLAN="marketplace-plan"
SQL_SERVER="marketplace-sql-${SQL_LOCATION}-${SUFFIX}"   # a failed create reserves the name in that region
SQL_DB="marketplace"
SQL_ADMIN="marketplaceadmin"
EMAIL_SERVICE="marketplace-email-${SUFFIX}"
ACS="marketplace-acs-${SUFFIX}"
API_APP="marketplace-api-${SUFFIX}"
WEB_APP="marketplace-web-${SUFFIX}"

cd "$(dirname "$0")/../.."
say() { printf '\n==> %s\n' "$*"; }
exists() { "$@" >/dev/null 2>&1; }
random() { openssl rand -hex 32; }
setting() { az webapp config appsettings list -g "$RG" -n "$1" --query "[?name=='$2'].value | [0]" -o tsv 2>/dev/null; }
site() { az resource show -g "$RG" -n "$1" --resource-type Microsoft.Web/sites --query "properties.$2" -o tsv; }

if [ "${1:-}" = "grant-role" ]; then
  [ $# -eq 3 ] || { echo "Usage: $0 grant-role EMAIL None|Support|Admin" >&2; exit 2; }
  # Runs the API's command on this machine against the deployed database, through a
  # firewall rule for this machine's address that is removed again afterwards.
  MY_IP="$(curl -fsS https://api.ipify.org)"
  RULE="grant-role-$$"
  az sql server firewall-rule create -g "$RG" -s "$SQL_SERVER" -n "$RULE" --start-ip-address "$MY_IP" --end-ip-address "$MY_IP" -o none
  trap 'az sql server firewall-rule delete -g "$RG" -s "$SQL_SERVER" -n "$RULE" -o none' EXIT
  [ -f scripts/dev-env.sh ] && . scripts/dev-env.sh
  ASPNETCORE_ENVIRONMENT="$ASPNETCORE_ENV" \
  Database__ConnectionString="$(setting "$API_APP" Database__ConnectionString)" \
  Auth__SigningKey="$(setting "$API_APP" Auth__SigningKey)" \
    dotnet run --project src/Marketplace.Api --no-launch-profile -- grant-platform-role "$2" "$3"
  exit
fi

if [ "${1:-}" = "use-stripe" ]; then
  # The secrets are read without echo and go straight into App Service settings; later
  # deploys leave them alone. Staging refuses live keys, so no real money can move here.
  echo "Webhook endpoint to register in Stripe (test mode): https://$(site "$API_APP" defaultHostName)/v1/webhooks/payments"
  echo "Events: checkout.session.completed, checkout.session.expired,"
  echo "        checkout.session.async_payment_succeeded, checkout.session.async_payment_failed"
  read -r -s -p "Stripe test secret key (sk_test_... or rk_test_...): " STRIPE_KEY; echo
  read -r -s -p "Webhook signing secret (whsec_...): " STRIPE_WEBHOOK; echo
  case "$STRIPE_KEY" in sk_test_*|rk_test_*) ;; *) echo "That is not a Stripe test-mode key." >&2; exit 2 ;; esac
  case "$STRIPE_WEBHOOK" in whsec_*) ;; *) echo "That is not a webhook signing secret." >&2; exit 2 ;; esac
  az webapp config appsettings set -g "$RG" -n "$API_APP" -o none --settings \
    Payments__Provider=Stripe "Payments__StripeSecretKey=${STRIPE_KEY}" "Payments__WebhookSecret=${STRIPE_WEBHOOK}" \
    "Payments__ReturnBaseUrl=https://$(site "$WEB_APP" defaultHostName)"
  echo "Stripe is configured; the API restarts with it. Providers must set up payouts again with Stripe."
  exit
fi

if [ "${1:-}" = "use-sandbox" ]; then
  az webapp config appsettings set -g "$RG" -n "$API_APP" -o none --settings Payments__Provider=Sandbox
  az webapp config appsettings delete -g "$RG" -n "$API_APP" -o none --setting-names Payments__StripeSecretKey
  echo "The sandbox processor is back; the API restarts with it."
  exit
fi

TAG="$(git rev-parse --short HEAD)"
git diff --quiet HEAD -- || TAG="${TAG}-$(date +%H%M%S)"   # uncommitted changes get their own tag

say "Resource group, registry, identity"
exists az group show -n "$RG" || az group create -n "$RG" -l "$LOCATION" -o none
exists az acr show -n "$ACR" || az acr create -g "$RG" -n "$ACR" --sku Basic --admin-enabled false -o none
exists az identity show -g "$RG" -n "$IDENTITY" || az identity create -g "$RG" -n "$IDENTITY" -o none
IDENTITY_ID="$(az identity show -g "$RG" -n "$IDENTITY" --query id -o tsv)"
ACR_ID="$(az acr show -n "$ACR" --query id -o tsv)"
ACR_SERVER="$(az acr show -n "$ACR" --query loginServer -o tsv)"
PRINCIPAL="$(az identity show -g "$RG" -n "$IDENTITY" --query principalId -o tsv)"
# Filtered by object id: looking a brand-new identity up by name can fail until the directory catches up.
[ -n "$(az role assignment list --scope "$ACR_ID" --query "[?principalId=='${PRINCIPAL}' && roleDefinitionName=='AcrPull'] | [0].id" -o tsv 2>/dev/null)" ] ||
  az role assignment create --assignee-object-id "$PRINCIPAL" --assignee-principal-type ServicePrincipal --role AcrPull --scope "$ACR_ID" -o none

IDENTITY_CLIENT="$(az identity show -g "$RG" -n "$IDENTITY" --query clientId -o tsv)"

say "SQL database"
# The admin password is rotated on every deploy, so it never needs to be stored outside Azure.
SQL_PASSWORD="Aa1!$(random)"
if exists az sql server show -g "$RG" -n "$SQL_SERVER"; then
  az sql server update -g "$RG" -n "$SQL_SERVER" --admin-password "$SQL_PASSWORD" -o none
else
  az sql server create -g "$RG" -n "$SQL_SERVER" -l "$SQL_LOCATION" --admin-user "$SQL_ADMIN" --admin-password "$SQL_PASSWORD" --minimal-tls-version 1.2 -o none
  # 0.0.0.0 lets Azure-hosted services connect (the container apps); nothing else is opened.
  az sql server firewall-rule create -g "$RG" -s "$SQL_SERVER" -n AllowAzureServices --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none
fi
exists az sql db show -g "$RG" -s "$SQL_SERVER" -n "$SQL_DB" ||
  az sql db create -g "$RG" -s "$SQL_SERVER" -n "$SQL_DB" --edition Basic --capacity 5 --max-size 2GB --backup-storage-redundancy Local -o none
DB_CONNECTION="Server=tcp:${SQL_SERVER}.database.windows.net,1433;Database=${SQL_DB};User ID=${SQL_ADMIN};Password=${SQL_PASSWORD};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60"

say "Email (Azure Communication Services, Azure-managed sender domain)"
# Plain resource-manager calls, so the optional "communication" CLI extension is not needed.
# Registering a resource provider needs subscription rights; the deploy identity used by
# GitHub only has the resource group, so this is skipped once it is registered.
[ "$(az provider show -n Microsoft.Communication --query registrationState -o tsv 2>/dev/null)" = "Registered" ] ||
  az provider register --namespace Microsoft.Communication --wait -o none || true
COMMUNICATION="/subscriptions/$(az account show --query id -o tsv)/resourceGroups/${RG}/providers/Microsoft.Communication"
EMAIL_DOMAIN_ID="${COMMUNICATION}/emailServices/${EMAIL_SERVICE}/domains/AzureManagedDomain"
ACS_ID="${COMMUNICATION}/communicationServices/${ACS}"
ensure() { # ensure RESOURCE_ID JSON
  exists az resource show --ids "$1" --api-version 2023-04-01 ||
    az resource create --id "$1" --api-version 2023-04-01 --is-full-object --properties "$2" -o none
}
ensure "${COMMUNICATION}/emailServices/${EMAIL_SERVICE}" '{"location":"global","properties":{"dataLocation":"United States"}}'
ensure "$EMAIL_DOMAIN_ID" '{"location":"global","properties":{"domainManagement":"AzureManaged"}}'
ensure "$ACS_ID" "{\"location\":\"global\",\"properties\":{\"dataLocation\":\"United States\",\"linkedDomains\":[\"${EMAIL_DOMAIN_ID}\"]}}"
FROM_ADDRESS="DoNotReply@$(az resource show --ids "$EMAIL_DOMAIN_ID" --api-version 2023-04-01 --query properties.fromSenderDomain -o tsv)"
EMAIL_CONNECTION="$(az rest --method post --url "https://management.azure.com${ACS_ID}/listKeys?api-version=2023-04-01" --query primaryConnectionString -o tsv)"
[ -n "$EMAIL_CONNECTION" ] || { echo "Could not read the email connection string." >&2; exit 1; }

say "Build images ($TAG)"
# Built on this machine and pushed: registry-side builds (ACR Tasks) are not available on every subscription.
az acr login -n "$ACR" -o none
docker buildx build --platform linux/amd64 --push -q -t "${ACR_SERVER}/api:${TAG}" -f infra/docker/api.Dockerfile .
docker buildx build --platform linux/amd64 --push -q -t "${ACR_SERVER}/web:${TAG}" -f infra/docker/web.Dockerfile --build-arg "APP_ENV=${APP_ENV}" apps/web

say "App Service plan and apps"
exists az appservice plan show -g "$RG" -n "$PLAN" || az appservice plan create -g "$RG" -n "$PLAN" -l "$LOCATION" --is-linux --sku B1 -o none
PLAN_ID="$(az appservice plan show -g "$RG" -n "$PLAN" --query id -o tsv)"
# One declarative call per app creates it or moves it to the new image. (Plain resource
# calls: `az webapp create/show` depend on an XML library that is broken in some CLI installs.)
for app in "$API_APP:api" "$WEB_APP:web"; do
  az resource create -g "$RG" -n "${app%%:*}" --resource-type Microsoft.Web/sites --api-version 2023-12-01 --is-full-object -o none --properties "{
    \"location\": \"${LOCATION}\", \"kind\": \"app,linux,container\",
    \"identity\": {\"type\": \"UserAssigned\", \"userAssignedIdentities\": {\"${IDENTITY_ID}\": {}}},
    \"properties\": {\"serverFarmId\": \"${PLAN_ID}\", \"httpsOnly\": true, \"siteConfig\": {
      \"linuxFxVersion\": \"DOCKER|${ACR_SERVER}/${app##*:}:${TAG}\",
      \"acrUseManagedIdentityCreds\": true, \"acrUserManagedIdentityID\": \"${IDENTITY_CLIENT}\",
      \"alwaysOn\": true, \"ftpsState\": \"Disabled\", \"minTlsVersion\": \"1.2\"}}}"
  az webapp log config -g "$RG" -n "${app%%:*}" --docker-container-logging filesystem -o none
done
SITE_URL="https://$(site "$WEB_APP" defaultHostName)"
API_URL="https://$(site "$API_APP" defaultHostName)"

say "Settings"
# Keys that sign tokens and seal the session cookie survive redeploys so people stay signed in.
SIGNING_KEY="$(setting "$API_APP" Auth__SigningKey)"; SIGNING_KEY="${SIGNING_KEY:-$(random)}"
SESSION_SECRET="$(setting "$WEB_APP" SESSION_SECRET)"; SESSION_SECRET="${SESSION_SECRET:-$(random)}"
WEBHOOK_SECRET="$(setting "$API_APP" Payments__WebhookSecret)"; WEBHOOK_SECRET="${WEBHOOK_SECRET:-$(random)}"
# Encrypts stored service addresses. It must never change once bookings exist, or they cannot be read.
ADDRESS_KEY="$(setting "$API_APP" Bookings__AddressEncryptionKey)"; ADDRESS_KEY="${ADDRESS_KEY:-$(openssl rand -base64 32)}"
# The API migrates and loads the fictional sample data when it starts (one instance only).
az webapp config appsettings set -g "$RG" -n "$API_APP" -o none --settings \
  WEBSITES_PORT=8080 "ASPNETCORE_ENVIRONMENT=${ASPNETCORE_ENV}" \
  "Database__ConnectionString=${DB_CONNECTION}" Database__MigrateOnStartup=true Database__SeedDemoData=true \
  "Auth__SigningKey=${SIGNING_KEY}" \
  "Payments__WebhookSecret=${WEBHOOK_SECRET}" "Payments__ReturnBaseUrl=${SITE_URL}" "Notifications__SiteUrl=${SITE_URL}" "Bookings__AddressEncryptionKey=${ADDRESS_KEY}" \
  Email__Provider=AzureCommunicationServices "Email__ConnectionString=${EMAIL_CONNECTION}" "Email__FromAddress=${FROM_ADDRESS}" \
  "WebClient__AllowedOrigins__0=${SITE_URL}"
az webapp config set -g "$RG" -n "$API_APP" --generic-configurations '{"healthCheckPath": "/health/ready"}' -o none
az webapp config appsettings set -g "$RG" -n "$WEB_APP" -o none --settings \
  WEBSITES_PORT=8080 "SITE_URL=${SITE_URL}" "API_BASE_URL=${API_URL}" "SESSION_SECRET=${SESSION_SECRET}"

say "Only the web app may call the API"
if [ -z "$(az webapp config access-restriction show -g "$RG" -n "$API_APP" --query "ipSecurityRestrictions[?starts_with(name, 'web-')] | [0].name" -o tsv)" ]; then
  n=0
  site "$WEB_APP" possibleOutboundIpAddresses | tr ',' '\n' | sed 's|$|/32|' | xargs -n 8 | tr ' ' ',' |
  while IFS= read -r ranges; do
    n=$((n + 1))
    az webapp config access-restriction add -g "$RG" -n "$API_APP" --rule-name "web-$n" --action Allow --priority $((100 + n)) --ip-address "$ranges" -o none
  done
fi

az webapp restart -g "$RG" -n "$API_APP" -o none
az webapp restart -g "$RG" -n "$WEB_APP" -o none
say "Deployed: ${SITE_URL}"

# Committed: IDs and names only, no secrets. Used by the pipeline (-var-file=envs/poc.tfvars).

subscription_id = "00000000-0000-0000-0000-000000000000"
location        = "uksouth"
environment     = "poc"

tags = {
  # owner      = "data-platform"
  # costCentre = "..."
}

# --- From vending --------------------------------------------------------------
container_registry = {
  name                = "acrvendedexample"
  resource_group_name = "rg-shared-example"
}

log_analytics_workspace = {
  name                = "log-vended-example"
  resource_group_name = "rg-shared-example"
}

container_apps_subnet_id   = "/subscriptions/.../resourceGroups/rg-network/providers/Microsoft.Network/virtualNetworks/vnet-spoke/subnets/snet-containerapps"
private_endpoint_subnet_id = "/subscriptions/.../resourceGroups/rg-network/providers/Microsoft.Network/virtualNetworks/vnet-spoke/subnets/snet-privateendpoints"

# Hub VNet (connectivity subscription) so the hub DNS resolver can resolve the app.
app_dns_zone_vnet_ids = [
  "/subscriptions/.../resourceGroups/rg-connectivity/providers/Microsoft.Network/virtualNetworks/vnet-hub",
]

# --- Entra ---------------------------------------------------------------------
entra = {
  tenant_id = "00000000-0000-0000-0000-000000000000"
  client_id = "00000000-0000-0000-0000-000000000000"
}

# --- Storage -------------------------------------------------------------------
create_storage_account = true
storage_account_name   = "stlzuploadpoc001"

# Optional: also write into existing data landing zone accounts.
# existing_storage_account_ids = ["/subscriptions/.../storageAccounts/stdlzraw001"]

destinations = [
  {
    id                 = "finance-raw"
    display_name       = "Finance – raw"
    description        = "Monthly ledger extracts."
    file_system        = "raw"
    path_prefix        = "finance/incoming"
    required_role      = "Upload.Finance"
    allowed_extensions = ["csv", "xlsx"]
    max_size_mb        = 250
  },
  # {
  #   id                 = "hr-raw"
  #   display_name       = "HR – raw"
  #   account_name       = "stdlzraw001"   # an existing account
  #   file_system        = "hr"
  #   required_role      = "Upload.HR"
  #   allowed_extensions = ["json", "parquet"]
  # },
]

# image_tag is passed by the pipeline.

# A new Data Lake Gen2 account for the PoC: private endpoints only, Entra auth only.

resource "azurerm_storage_account" "data" {
  count = var.create_storage_account ? 1 : 0

  name                     = var.storage_account_name
  resource_group_name      = azurerm_resource_group.app.name
  location                 = azurerm_resource_group.app.location
  account_kind             = "StorageV2"
  account_tier             = "Standard"
  account_replication_type = var.storage_replication_type
  is_hns_enabled           = true

  public_network_access_enabled   = false
  shared_access_key_enabled       = false
  default_to_oauth_authentication = true
  allow_nested_items_to_be_public = false
  local_user_enabled              = false
  https_traffic_only_enabled      = true
  min_tls_version                 = "TLS1_2"

  network_rules {
    default_action = "Deny"
    bypass         = ["AzureServices"]
  }

  blob_properties {
    delete_retention_policy {
      days = 14
    }
    container_delete_retention_policy {
      days = 14
    }
  }

  tags = local.tags

  lifecycle {
    precondition {
      condition     = var.storage_account_name != null
      error_message = "Set storage_account_name when create_storage_account is true."
    }
  }
}

locals {
  created_account_name = var.create_storage_account ? azurerm_storage_account.data[0].name : null

  # File systems on the new account, created via ARM (works with no data-plane access).
  created_file_systems = var.create_storage_account ? toset([
    for d in var.destinations : d.file_system if d.account_name == null
  ]) : toset([])

  storage_endpoints = var.create_storage_account ? toset(["blob", "dfs"]) : toset([])

  # Static keys so for_each is known at plan time even before the account exists.
  storage_role_scopes = merge(
    var.create_storage_account ? { created = azurerm_storage_account.data[0].id } : {},
    { for i, id in var.existing_storage_account_ids : "existing-${i}" => id },
  )
}

resource "azurerm_storage_container" "file_system" {
  for_each = local.created_file_systems

  name                  = each.value
  storage_account_id    = azurerm_storage_account.data[0].id
  container_access_type = "private"
}

resource "azurerm_private_endpoint" "storage" {
  for_each = local.storage_endpoints

  name                = "pe-${var.storage_account_name}-${each.key}"
  location            = azurerm_resource_group.app.location
  resource_group_name = azurerm_resource_group.app.name
  subnet_id           = var.private_endpoint_subnet_id
  tags                = local.tags

  private_service_connection {
    name                           = "psc-${var.storage_account_name}-${each.key}"
    private_connection_resource_id = azurerm_storage_account.data[0].id
    subresource_names              = [each.key]
    is_manual_connection           = false
  }

  dynamic "private_dns_zone_group" {
    for_each = var.manage_private_dns_zone_groups ? [1] : []
    content {
      name                 = "default"
      private_dns_zone_ids = [var.private_dns_zone_ids[each.key]]
    }
  }

  lifecycle {
    # CAF's DeployIfNotExists policy adds the zone group after creation; don't fight it.
    ignore_changes = [private_dns_zone_group]
  }
}

# The app writes through its managed identity; no keys, no SAS.
resource "azurerm_role_assignment" "storage" {
  for_each = local.storage_role_scopes

  scope                = each.value
  role_definition_name = "Storage Blob Data Contributor"
  principal_id         = azurerm_user_assigned_identity.app.principal_id
  principal_type       = "ServicePrincipal"
}

locals {
  name = "${var.name_prefix}-${var.environment}"
  tags = merge({ application = "lz-uploader", environment = var.environment }, var.tags)
}

resource "azurerm_resource_group" "app" {
  name     = coalesce(var.resource_group_name, "rg-${local.name}")
  location = var.location
  tags     = local.tags
}

# --- Vended resources (read, never managed here) ------------------------------

data "azurerm_container_registry" "vended" {
  name                = var.container_registry.name
  resource_group_name = var.container_registry.resource_group_name
}

data "azurerm_log_analytics_workspace" "vended" {
  name                = var.log_analytics_workspace.name
  resource_group_name = var.log_analytics_workspace.resource_group_name
}

# --- Identity: the app's only credential ---------------------------------------

resource "azurerm_user_assigned_identity" "app" {
  name                = "id-${local.name}"
  location            = azurerm_resource_group.app.location
  resource_group_name = azurerm_resource_group.app.name
  tags                = local.tags
}

resource "azurerm_role_assignment" "acr_pull" {
  count                = var.assign_acr_pull ? 1 : 0
  scope                = data.azurerm_container_registry.vended.id
  role_definition_name = "AcrPull"
  principal_id         = azurerm_user_assigned_identity.app.principal_id
  principal_type       = "ServicePrincipal"
}

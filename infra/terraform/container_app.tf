# Internal-only Container Apps environment in the vended subnet, plus the app itself.

resource "azurerm_container_app_environment" "this" {
  name                           = "cae-${local.name}"
  location                       = azurerm_resource_group.app.location
  resource_group_name            = azurerm_resource_group.app.name
  infrastructure_subnet_id       = var.container_apps_subnet_id
  internal_load_balancer_enabled = true
  logs_destination               = "log-analytics"
  log_analytics_workspace_id     = data.azurerm_log_analytics_workspace.vended.id
  tags                           = local.tags

  workload_profile {
    name                  = "Consumption"
    workload_profile_type = "Consumption"
  }
}

# Private DNS so <app>.<env-default-domain> resolves to the environment's internal IP.
resource "azurerm_private_dns_zone" "app" {
  count               = var.create_app_dns_zone ? 1 : 0
  name                = azurerm_container_app_environment.this.default_domain
  resource_group_name = azurerm_resource_group.app.name
  tags                = local.tags
}

resource "azurerm_private_dns_a_record" "app_wildcard" {
  count               = var.create_app_dns_zone ? 1 : 0
  name                = "*"
  zone_name           = azurerm_private_dns_zone.app[0].name
  resource_group_name = azurerm_resource_group.app.name
  ttl                 = 300
  records             = [azurerm_container_app_environment.this.static_ip_address]
}

resource "azurerm_private_dns_zone_virtual_network_link" "app" {
  for_each = var.create_app_dns_zone ? { for i, id in var.app_dns_zone_vnet_ids : tostring(i) => id } : {}

  name                  = "link-${each.key}"
  resource_group_name   = azurerm_resource_group.app.name
  private_dns_zone_name = azurerm_private_dns_zone.app[0].name
  virtual_network_id    = each.value
  registration_enabled  = false
  tags                  = local.tags
}

locals {
  # Destinations become Uploader__Destinations__N__* environment variables,
  # which ASP.NET Core binds straight into UploaderOptions.
  destination_env = flatten([
    for i, d in var.destinations : concat(
      [
        { name = "Uploader__Destinations__${i}__Id", value = d.id },
        { name = "Uploader__Destinations__${i}__DisplayName", value = d.display_name },
        { name = "Uploader__Destinations__${i}__AccountName", value = d.account_name != null ? d.account_name : local.created_account_name },
        { name = "Uploader__Destinations__${i}__FileSystem", value = d.file_system },
        { name = "Uploader__Destinations__${i}__RequiredRole", value = d.required_role },
        { name = "Uploader__Destinations__${i}__MaxSizeMb", value = tostring(d.max_size_mb) },
      ],
      d.description != "" ? [{ name = "Uploader__Destinations__${i}__Description", value = d.description }] : [],
      d.path_prefix != "" ? [{ name = "Uploader__Destinations__${i}__PathPrefix", value = d.path_prefix }] : [],
      [for j, ext in d.allowed_extensions : { name = "Uploader__Destinations__${i}__AllowedExtensions__${j}", value = ext }],
    )
  ])

  app_env = concat(
    [
      { name = "AzureAd__Instance", value = var.entra.instance },
      { name = "AzureAd__TenantId", value = var.entra.tenant_id },
      { name = "AzureAd__ClientId", value = var.entra.client_id },
      { name = "Uploader__ApiScope", value = var.entra.api_scope },
      { name = "Uploader__ManagedIdentityClientId", value = azurerm_user_assigned_identity.app.client_id },
      { name = "AZURE_CLIENT_ID", value = azurerm_user_assigned_identity.app.client_id },
    ],
    local.destination_env,
  )
}

resource "azurerm_container_app" "uploader" {
  name                         = "ca-${local.name}"
  container_app_environment_id = azurerm_container_app_environment.this.id
  resource_group_name          = azurerm_resource_group.app.name
  revision_mode                = "Single"
  workload_profile_name        = "Consumption"
  tags                         = local.tags

  identity {
    type         = "UserAssigned"
    identity_ids = [azurerm_user_assigned_identity.app.id]
  }

  registry {
    server   = data.azurerm_container_registry.vended.login_server
    identity = azurerm_user_assigned_identity.app.id
  }

  ingress {
    # "External" to the environment = reachable from the VNet. The environment itself is
    # internal-only, so nothing here is exposed to the internet.
    external_enabled           = true
    target_port                = 8080
    transport                  = "auto"
    allow_insecure_connections = false

    traffic_weight {
      latest_revision = true
      percentage      = 100
    }
  }

  template {
    min_replicas = var.min_replicas
    max_replicas = var.max_replicas

    container {
      name   = "uploader"
      image  = "${data.azurerm_container_registry.vended.login_server}/${var.image_repository}:${var.image_tag}"
      cpu    = 0.5
      memory = "1Gi"

      dynamic "env" {
        for_each = local.app_env
        content {
          name  = env.value.name
          value = env.value.value
        }
      }

      liveness_probe {
        transport = "HTTP"
        port      = 8080
        path      = "/healthz"
      }

      readiness_probe {
        transport = "HTTP"
        port      = 8080
        path      = "/healthz"
      }
    }

    http_scale_rule {
      name                = "http"
      concurrent_requests = "20"
    }
  }

  # The identity must be able to pull the image and reach storage before the first revision starts.
  depends_on = [azurerm_role_assignment.acr_pull, azurerm_role_assignment.storage]
}

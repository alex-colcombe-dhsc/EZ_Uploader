output "app_url" {
  description = "Add this (with a trailing /) as a SPA redirect URI on the Entra app registration."
  value       = "https://${azurerm_container_app.uploader.ingress[0].fqdn}"
}

output "environment_default_domain" {
  description = "Private DNS zone name the hub resolver needs to know about."
  value       = azurerm_container_app_environment.this.default_domain
}

output "environment_static_ip" {
  description = "Internal IP the wildcard record points to."
  value       = azurerm_container_app_environment.this.static_ip_address
}

output "app_identity" {
  description = "Managed identity the app runs as. Grant it access to any other storage it should write to."
  value = {
    client_id    = azurerm_user_assigned_identity.app.client_id
    principal_id = azurerm_user_assigned_identity.app.principal_id
  }
}

output "storage_account_name" {
  value = local.created_account_name
}

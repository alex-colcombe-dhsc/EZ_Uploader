# ---------------------------------------------------------------------------
# Where it goes
# ---------------------------------------------------------------------------

variable "subscription_id" {
  description = "The vended application subscription."
  type        = string
}

variable "location" {
  description = "Azure region; must match the region of the vended VNet."
  type        = string
  default     = "uksouth"
}

variable "name_prefix" {
  description = "Short prefix used in resource names."
  type        = string
  default     = "lzupload"
}

variable "environment" {
  description = "Environment label, e.g. poc, dev, prod."
  type        = string
  default     = "poc"
}

variable "resource_group_name" {
  description = "Resource group for the app's resources. Leave null to use rg-<prefix>-<env>."
  type        = string
  default     = null
}

variable "tags" {
  description = "Extra tags. Add whatever your landing zone's tagging policy requires."
  type        = map(string)
  default     = {}
}

# ---------------------------------------------------------------------------
# Things the subscription vending process already created
# ---------------------------------------------------------------------------

variable "container_registry" {
  description = "Vended Azure Container Registry (Premium, private endpoint)."
  type = object({
    name                = string
    resource_group_name = string
  })
}

variable "assign_acr_pull" {
  description = "Grant the app identity AcrPull on the registry. Set false if the platform team does this for you."
  type        = bool
  default     = true
}

variable "log_analytics_workspace" {
  description = "Vended Log Analytics workspace for Container Apps logs."
  type = object({
    name                = string
    resource_group_name = string
  })
}

variable "container_apps_subnet_id" {
  description = "Subnet for the Container Apps environment: /27 or larger, delegated to Microsoft.App/environments, otherwise empty."
  type        = string
}

variable "private_endpoint_subnet_id" {
  description = "Subnet for storage private endpoints."
  type        = string
}

# ---------------------------------------------------------------------------
# DNS
# ---------------------------------------------------------------------------

variable "manage_private_dns_zone_groups" {
  description = <<-EOT
    Attach the storage private endpoints to the hub's privatelink DNS zones from Terraform.
    In most CAF landing zones a DeployIfNotExists policy does this automatically, so leave false.
  EOT
  type        = bool
  default     = false
}

variable "private_dns_zone_ids" {
  description = "Hub privatelink zone IDs, only used when manage_private_dns_zone_groups is true."
  type = object({
    blob = optional(string)
    dfs  = optional(string)
  })
  default = {}
}

variable "create_app_dns_zone" {
  description = <<-EOT
    Create the private DNS zone that makes the internal Container Apps environment resolvable
    (<env-default-domain> with a wildcard A record). Set false if the platform team owns this.
  EOT
  type        = bool
  default     = true
}

variable "app_dns_zone_vnet_ids" {
  description = "VNets to link the app's DNS zone to; usually the hub VNet where the DNS resolver lives."
  type        = list(string)
  default     = []
}

# ---------------------------------------------------------------------------
# Storage the uploader writes to
# ---------------------------------------------------------------------------

variable "create_storage_account" {
  description = "Create a new Data Lake account for the PoC. Set false to only target existing accounts."
  type        = bool
  default     = true
}

variable "storage_account_name" {
  description = "Name for the new account (3-24 lower-case letters/digits, globally unique)."
  type        = string
  default     = null

  validation {
    condition     = var.storage_account_name == null || can(regex("^[a-z0-9]{3,24}$", var.storage_account_name))
    error_message = "storage_account_name must be 3-24 lower-case letters or digits."
  }
}

variable "storage_replication_type" {
  description = "LRS for a PoC; ZRS or GZRS for anything real."
  type        = string
  default     = "LRS"
}

variable "existing_storage_account_ids" {
  description = <<-EOT
    Resource IDs of existing Data Lake accounts (e.g. your data landing zone's raw account) that
    destinations write to. The app identity is given Storage Blob Data Contributor on each.
    Those accounts must already have private endpoints reachable from the Container Apps subnet.
  EOT
  type        = list(string)
  default     = []
}

variable "destinations" {
  description = <<-EOT
    Upload destinations. account_name omitted = the account this module creates.
    required_role must match an app role on the Entra app registration.
  EOT
  type = list(object({
    id                 = string
    display_name       = string
    description        = optional(string, "")
    account_name       = optional(string)
    file_system        = string
    path_prefix        = optional(string, "")
    required_role      = string
    allowed_extensions = list(string)
    max_size_mb        = optional(number, 100)
  }))

  validation {
    condition     = length(var.destinations) > 0
    error_message = "Configure at least one destination."
  }

  validation {
    condition     = alltrue([for d in var.destinations : d.account_name != null || var.create_storage_account])
    error_message = "Each destination needs account_name when create_storage_account is false."
  }

  validation {
    condition     = length(distinct([for d in var.destinations : d.id])) == length(var.destinations)
    error_message = "Destination ids must be unique."
  }
}

# ---------------------------------------------------------------------------
# The app
# ---------------------------------------------------------------------------

variable "entra" {
  description = "The uploader's Entra app registration (one registration acts as both SPA and API)."
  type = object({
    tenant_id = string
    client_id = string
    instance  = optional(string, "https://login.microsoftonline.com/")
    api_scope = optional(string, "access_as_user")
  })
}

variable "image_repository" {
  description = "Repository in the vended registry."
  type        = string
  default     = "lz-uploader"
}

variable "image_tag" {
  description = "Image tag to deploy (the pipeline passes the commit SHA)."
  type        = string
}

variable "min_replicas" {
  description = "1 avoids cold starts; 0 is cheaper."
  type        = number
  default     = 1
}

variable "max_replicas" {
  type    = number
  default = 3
}

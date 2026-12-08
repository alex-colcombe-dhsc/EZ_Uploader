terraform {
  required_version = ">= 1.9" # cross-variable validation

  required_providers {
    azurerm = {
      source  = "hashicorp/azurerm"
      version = "~> 4.30"
    }
  }

  # Partial config: terraform init -backend-config=backend.hcl
  # (see backend.hcl.example). use_azuread_auth because state accounts in a
  # CAF landing zone normally have shared keys disabled too.
  backend "azurerm" {}
}

provider "azurerm" {
  subscription_id = var.subscription_id

  # Talk to storage with Entra tokens, never account keys.
  storage_use_azuread = true

  features {
    storage {
      # The storage account has public access disabled, so a runner outside the
      # VNet can't reach its data plane. Everything here is done via ARM instead.
      data_plane_available = false
    }
  }
}

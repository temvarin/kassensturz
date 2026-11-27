// Kassensturz on Azure (App Service F1 + Blob Storage LRS + capped Log Analytics, ~$0.001/month).
// Validate: az bicep build --file infra/main.bicep && az bicep lint --file infra/main.bicep
// Deploy:   az deployment group create -g rg-kassensturz -f infra/main.bicep

targetScope = 'resourceGroup'

@description('Region for all resources.')
param location string = resourceGroup().location

@description('Base name prefix.')
param namePrefix string = 'kassensturz'

@description('Unique web app name.')
param webAppName string = 'kassensturz-temvarin'

@description('Existing App Service Plan name.')
param appServicePlanName string = 'ASP-rgkassensturz-8c1f'

@description('Optional monthly cost alert emails (leave empty to skip creating/modifying the budget resource).')
param budgetContactEmails array = []

@description('Monthly budget guardrail in billing currency.')
param budgetAmount int = 3

@description('Budget start date (yyyy-MM-01).')
param budgetStartDate string = '2026-12-01'

var storageName = take('st${replace(namePrefix, '-', '')}${uniqueString(resourceGroup().id)}', 24)
var storageBlobDataContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'

// -----------------------------------------------------------------------------
// 1. Observability (free 5 GB/month tier, 0.15 GB/day cap) & Budget Guardrail
// -----------------------------------------------------------------------------

resource workspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: 'log-${namePrefix}'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: json('0.15') }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-${namePrefix}'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: workspace.id
    IngestionMode: 'LogAnalytics'
  }
}

resource budget 'Microsoft.Consumption/budgets@2023-05-01' = if (!empty(budgetContactEmails)) {
  name: 'budget-alert'
  properties: {
    category: 'Cost'
    amount: budgetAmount
    timeGrain: 'Monthly'
    timePeriod: { startDate: budgetStartDate }
    notifications: {
      half: { enabled: true, operator: 'GreaterThan', threshold: 50, thresholdType: 'Actual', contactEmails: budgetContactEmails }
      all: { enabled: true, operator: 'GreaterThan', threshold: 100, thresholdType: 'Actual', contactEmails: budgetContactEmails }
    }
  }
}

// -----------------------------------------------------------------------------
// 2. Document Storage (Blob ETag CAS + 180-day Blob Versioning, zero shared keys)
// -----------------------------------------------------------------------------

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    accessTier: 'Hot'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }

  resource blobService 'blobServices' = {
    name: 'default'
    properties: {
      isVersioningEnabled: true
    }

    resource documents 'containers' = {
      name: 'documents'
      properties: {
        publicAccess: 'None'
      }
    }
  }

  resource lifecycle 'managementPolicies' = {
    name: 'default'
    properties: {
      policy: {
        rules: [
          {
            enabled: true
            name: 'expire-old-versions'
            type: 'Lifecycle'
            definition: {
              actions: {
                version: {
                  delete: {
                    daysAfterCreationGreaterThan: 180
                  }
                }
              }
              filters: {
                blobTypes: ['blockBlob']
                prefixMatch: ['documents/']
              }
            }
          }
        ]
      }
    }
  }
}

// -----------------------------------------------------------------------------
// 3. App Service (Free Linux F1 plan + SystemAssigned Managed Identity)
// -----------------------------------------------------------------------------

resource plan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  kind: 'linux'
  sku: {
    name: 'F1'
    tier: 'Free'
    size: 'F1'
    family: 'F'
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

// Note: appSettings and authsettingsV2 stay out of Bicep so infrastructure updates never wipe Easy Auth secrets or members.
resource webApp 'Microsoft.Web/sites@2023-12-01' = {
  name: webAppName
  location: location
  kind: 'app,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: false
    }
  }
}

resource blobRole 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, webApp.id, storageBlobDataContributorRoleId)
  scope: storage
  properties: {
    principalId: webApp.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributorRoleId)
  }
}

output storageAccountName string = storage.name
output storageBlobEndpoint string = storage.properties.primaryEndpoints.blob

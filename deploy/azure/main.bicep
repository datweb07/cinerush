// =============================================================================
// CineRush — Phase 10 Cloud Proof IaC (Azure Bicep)
// Provisions:
//   1. Azure Container Registry (Basic)
//   2. Log Analytics Workspace
//   3. Azure Container Apps Managed Environment (Consumption, scale-to-zero)
//   4. Azure Database for PostgreSQL Flexible Server (Burstable B1ms, PG 16)
//   5. Azure Container App running CineRush non-root Docker image with
//      /health/live + /health/ready probes and automatic HTTPS ingress
//
// IMPORTANT: Always check current Azure for Students / Free Tier eligibility
//            before deploying, and run teardown-cloud-proof.ps1 immediately
//            after capturing portfolio screenshots to avoid any charges.
// =============================================================================

@description('Azure region (e.g., southeastasia, eastasia)')
param location string = resourceGroup().location

@description('Short unique prefix/suffix for globally unique names (lowercase alphanumeric, 3-10 chars)')
@minLength(3)
@maxLength(10)
param uniqueSuffix string

@description('Docker image tag to deploy from ACR (use mcr.microsoft.com/azuredocs/containerapps-helloworld:latest during initial bootstrap before first ACR push)')
param containerImage string = 'mcr.microsoft.com/azuredocs/containerapps-helloworld:latest'

@description('Use ACR registry credentials when containerImage points to our ACR')
param useAcrImage bool = false

@description('PostgreSQL administrator username')
param pgAdminUser string = 'cinerushadmin'

@secure()
@description('PostgreSQL administrator password (min 12 chars, complex)')
param pgAdminPassword string

@secure()
@description('JWT signing secret (min 32 bytes)')
param jwtSecretKey string

@secure()
@description('Mock payment webhook HMAC secret')
param mockWebhookSecret string

@secure()
@description('Optional external Redis/Valkey connection string (empty = graceful DB fallback)')
param redisConnectionString string = ''

@secure()
@description('Optional external CloudAMQP RabbitMQ URL (empty = in-process Channel fallback)')
param rabbitMqConnectionString string = ''

var acrName = toLower('acrcinerush${uniqueSuffix}')
var logAnalyticsName = 'law-cinerush-${uniqueSuffix}'
var caeName = 'cae-cinerush-${uniqueSuffix}'
var appName = 'ca-cinerush-web'
var pgServerName = toLower('pg-cinerush-${uniqueSuffix}')
var pgDbName = 'cinerush'

// 1. Azure Container Registry (Basic)
resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: acrName
  location: location
  sku: {
    name: 'Basic'
  }
  properties: {
    adminUserEnabled: true
  }
}

// 2. Log Analytics Workspace for Container Apps logs
resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: 30
  }
}

// 3. Azure Container Apps Environment
resource containerAppsEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: caeName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

// 4. Azure Database for PostgreSQL Flexible Server (PostgreSQL 16, Burstable B1ms)
resource pgServer 'Microsoft.DBforPostgreSQL/flexibleServers@2023-06-01-preview' = {
  name: pgServerName
  location: location
  sku: {
    name: 'Standard_B1ms'
    tier: 'Burstable'
  }
  properties: {
    version: '16'
    administratorLogin: pgAdminUser
    administratorLoginPassword: pgAdminPassword
    storage: {
      storageSizeGB: 32
    }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'
    }
    highAvailability: {
      mode: 'Disabled'
    }
  }
}

// Allow Azure services (including Container Apps) to reach PostgreSQL over TLS
resource pgFirewallAzure 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2023-06-01-preview' = {
  parent: pgServer
  name: 'AllowAllAzureServices'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// Enable pg_trgm extension in allow-list for CineRush fuzzy search
resource pgExtensions 'Microsoft.DBforPostgreSQL/flexibleServers/configurations@2023-06-01-preview' = {
  parent: pgServer
  name: 'azure.extensions'
  properties: {
    value: 'PG_TRGM'
    source: 'user-override'
  }
}

resource pgDatabase 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2023-06-01-preview' = {
  parent: pgServer
  name: pgDbName
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

var pgConnectionString = 'Host=${pgServer.properties.fullyQualifiedDomainName};Port=5432;Database=${pgDbName};Username=${pgAdminUser};Password=${pgAdminPassword};SSL Mode=Require;Trust Server Certificate=true;Maximum Pool Size=15'

// 5. Azure Container App (CineRush.Web)
resource containerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: appName
  location: location
  dependsOn: [
    pgDatabase
    pgFirewallAzure
    pgExtensions
  ]
  properties: {
    managedEnvironmentId: containerAppsEnv.id
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
      }
      registries: useAcrImage ? [
        {
          server: acr.properties.loginServer
          username: acr.listCredentials().username
          passwordSecretRef: 'acr-password'
        }
      ] : []
      secrets: concat(
        [
          { name: 'pg-conn', value: pgConnectionString }
          { name: 'jwt-secret', value: jwtSecretKey }
          { name: 'webhook-secret', value: mockWebhookSecret }
        ],
        useAcrImage ? [
          { name: 'acr-password', value: acr.listCredentials().passwords[0].value }
        ] : [],
        !empty(redisConnectionString) ? [
          { name: 'redis-conn', value: redisConnectionString }
        ] : [],
        !empty(rabbitMqConnectionString) ? [
          { name: 'rmq-conn', value: rabbitMqConnectionString }
        ] : []
      )
    }
    template: {
      containers: [
        {
          name: 'cinerush-web'
          image: containerImage
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          env: concat(
            [
              { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
              { name: 'PORT', value: '8080' }
              { name: 'HttpsRedirection__Enabled', value: 'false' }
              { name: 'Database__AutoMigrateAndSeed', value: 'true' }
              { name: 'Swagger__Enabled', value: 'true' }
              { name: 'Email__Provider', value: 'LogOnly' }
              { name: 'ConnectionStrings__DefaultConnection', secretRef: 'pg-conn' }
              { name: 'Jwt__SecretKey', secretRef: 'jwt-secret' }
              { name: 'Booking__MockWebhookSecret', secretRef: 'webhook-secret' }
            ],
            !empty(redisConnectionString) ? [
              { name: 'ConnectionStrings__Redis', secretRef: 'redis-conn' }
            ] : [],
            !empty(rabbitMqConnectionString) ? [
              { name: 'RabbitMQ__ConnectionString', secretRef: 'rmq-conn' }
            ] : []
          )
          probes: useAcrImage ? [
            {
              type: 'Liveness'
              httpGet: {
                path: '/health/live'
                port: 8080
              }
              initialDelaySeconds: 15
              periodSeconds: 30
            }
            {
              type: 'Readiness'
              httpGet: {
                path: '/health/ready'
                port: 8080
              }
              initialDelaySeconds: 10
              periodSeconds: 15
            }
          ] : []
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 2
        rules: [
          {
            name: 'http-concurrency'
            http: {
              metadata: {
                concurrentRequests: '50'
              }
            }
          }
        ]
      }
    }
  }
}

output appUrl string = 'https://${containerApp.properties.configuration.ingress.fqdn}'
output acrLoginServer string = acr.properties.loginServer
output acrName string = acr.name
output postgresHost string = pgServer.properties.fullyQualifiedDomainName
output resourceGroupName string = resourceGroup().name

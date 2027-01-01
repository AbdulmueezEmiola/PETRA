using './main.bicep'

// The demo platform's settings. Anything secret or specific to one run comes
// from an environment variable; the build fails if one is missing, so a
// deployment can't go out with a blank IP rule. See pipelines/README.md.

param location = 'francecentral'
param networkMode = 'public'
param sqlSize = 'free'
param redisSku = 'Balanced_B0'
param eventHubsThroughputUnits = 1
param budgetAmount = 100

param deployApps = bool(readEnvironmentVariable('DEPLOY_APPS'))
param imageTag = readEnvironmentVariable('IMAGE_TAG')
param allowedIpRange = readEnvironmentVariable('PETRA_ALLOWED_IP')
param geminiApiKey = readEnvironmentVariable('GEMINI_API_KEY')
param budgetEmail = readEnvironmentVariable('PETRA_BUDGET_EMAIL')

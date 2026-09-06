param(
    [string]$Runtime = "win-x64",
    [string]$OutputDirectory = "publish/server-win-x64"
)

$ErrorActionPreference = "Stop"

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repositoryRoot "MyCardBase.Server/MyCardBase.Server.csproj"
$outputPath = Join-Path $repositoryRoot $OutputDirectory

dotnet publish $projectPath `
    --configuration Release `
    --runtime $Runtime `
    --self-contained true `
    --output $outputPath

Write-Host "MyCardBase Server 已发布到: $outputPath"
Write-Host "每个终端都运行一份 Server，并通过 ConnectionStrings__MyCardBase 连接同一个 PostgreSQL。"
Write-Host "启动 Server 前还必须设置 Authentication__ApiKey。"

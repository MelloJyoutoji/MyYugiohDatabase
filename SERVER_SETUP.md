# MyCardBase PostgreSQL 多终端部署

当前结构为：

```text
电脑客户端 --> 电脑本地 MyCardBase.Server --\
                                              --> 常开电脑上的 PostgreSQL
手机客户端 --> 手机本地后端 ---------------/
```

每个终端运行自己的本地后端，并配置同一个 PostgreSQL 连接字符串。应用不需要用户登录，但 PostgreSQL 必须使用数据库账号和密码。

所有 `/api/*` 请求还必须携带共享的 API Key。API Key 使用 `X-Api-Key` 请求头传递，不要把它写进 Git 仓库。

## 0. 生成 API Key

API Key 与数据库密码是两套凭据。可以在 PowerShell 中生成一个 32 字节随机密钥：

```powershell
$apiKey = [Convert]::ToBase64String(
    [Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
$apiKey
```

妥善保存输出值。服务端和所有客户端必须使用完全相同的值。

## 1. 准备 PostgreSQL

在常开电脑安装 PostgreSQL，创建空数据库和专用账号：

```sql
CREATE ROLE mycardbase_app LOGIN PASSWORD '请替换为随机长密码';
CREATE DATABASE mycardbase OWNER mycardbase_app;
```

只允许通过 Tailscale 访问 PostgreSQL，不要在路由器上转发 `5432` 端口。

PostgreSQL 的 `pg_hba.conf` 可加入：

```text
host  mycardbase  mycardbase_app  100.64.0.0/10  scram-sha-256
```

同时让 PostgreSQL 监听常开电脑的 Tailscale 地址，并在 Windows 防火墙中只允许 Tailscale 网段访问 TCP `5432`。

## 2. 迁移现有 SQLite 数据

在项目根目录打开 PowerShell，将连接字符串只放入当前 PowerShell 进程：

```powershell
$env:ConnectionStrings__MyCardBase = "Host=常开电脑的Tailscale地址;Port=5432;Database=mycardbase;Username=mycardbase_app;Password=你的密码;SSL Mode=Prefer"
dotnet run --project .\MyCardBase.Migrator --configuration Release -- --source .\card_collection.db
```

迁移器会：

- 创建 PostgreSQL 表、索引、视图和更新时间触发器；
- 复制 `card_types`、`cards`、`card_versions`、`storage_locations` 和 `inventory_lots`；
- 保留现有主键并重置自增序列；
- 对比 SQLite 与 PostgreSQL 的每张表记录数；
- 在目标库已经存在 MyCardBase 表时停止，不会覆盖或修改现有结构。

当前 SQLite 预期数量：

```text
card_types: 18
cards: 488
card_versions: 635
storage_locations: 8
inventory_lots: 908
```

看到“SQLite 数据已成功迁移到 PostgreSQL”后，数据迁移完成。

## 3. 配置每个终端的本地后端

每个终端都设置相同的 PostgreSQL 连接字符串和 API Key：

```powershell
$env:ConnectionStrings__MyCardBase = "Host=常开电脑的Tailscale地址;Port=5432;Database=mycardbase;Username=mycardbase_app;Password=你的密码;SSL Mode=Prefer"
$env:Authentication__ApiKey = "前面生成的API Key"
```

然后在该终端启动本地后端：

```powershell
dotnet run --project .\MyCardBase.Server --configuration Release
```

本地健康检查：

```powershell
$headers = @{ "X-Api-Key" = $env:Authentication__ApiKey }
Invoke-RestMethod http://127.0.0.1:5080/api/health -Headers $headers
```

成功结果应包含：

```text
status   : ok
database : connected
```

## 4. 配置客户端

每个终端的客户端服务器地址填写：

```text
http://127.0.0.1:5080
```

客户端只访问同一终端上的本地后端，本地后端再访问常开电脑上的 PostgreSQL。

Windows 客户端从 `MYCARDBASE_API_KEY` 环境变量读取 API Key。设置一次用户级环境变量后，重新启动客户端：

```powershell
[Environment]::SetEnvironmentVariable(
    "MYCARDBASE_API_KEY",
    "前面生成的API Key",
    "User")
```

手机 PWA 首次打开时会要求输入 API Key。验证成功后，密钥保存在该设备当前站点的浏览器本地存储中；点击页面顶部的“更换密钥”可以清除并重新输入。不要在公共或不受信任的设备上保存共享密钥。

## 5. 正式保存连接字符串

不要把密码写进 Git 仓库中的 `appsettings.json`。Windows 上可以使用用户级环境变量：

```powershell
[Environment]::SetEnvironmentVariable(
    "ConnectionStrings__MyCardBase",
    "Host=常开电脑的Tailscale地址;Port=5432;Database=mycardbase;Username=mycardbase_app;Password=你的密码;SSL Mode=Prefer",
    "User")
```

设置后重新打开终端或重新启动本地后端。

API Key 也可以用相同方式保存为服务端用户级环境变量：

```powershell
[Environment]::SetEnvironmentVariable(
    "Authentication__ApiKey",
    "前面生成的API Key",
    "User")
```

部署到 Azure App Service 时，在应用的环境变量中新增 `Authentication__ApiKey`，值填写同一个 API Key。修改环境变量会重启应用。不要把密钥放进 `appsettings.json`、启动命令或仓库。

## 6. 云 PostgreSQL

如果以后将 PostgreSQL 放到 Supabase、腾讯云或其他云服务，只需要更换每个终端的 `ConnectionStrings__MyCardBase`。公网云数据库应使用服务商提供的 SSL 配置，通常设置为：

```text
SSL Mode=Require
```

应用代码和 API 不需要再次迁移。

## 7. 部署 API 到 Azure App Service

Azure App Service 只能访问它网络上可达的 PostgreSQL。当前电脑上的 Tailscale PostgreSQL 默认不能被 Azure App Service 直接访问；请先把数据库迁移到 Azure Database for PostgreSQL、Supabase、Neon 或其他提供公网 SSL 连接的 PostgreSQL 服务。App Service 免费层不代表 PostgreSQL 也免费。

迁移数据时，在本机 PowerShell 临时设置云数据库连接字符串，然后运行现有迁移器；迁移成功后再部署 API：

```powershell
$env:ConnectionStrings__MyCardBase = "Host=云数据库地址;Port=5432;Database=mycardbase;Username=用户名;Password=密码;SSL Mode=Require"
dotnet run --project .\MyCardBase.Migrator --configuration Release -- --source .\card_collection.db
```

### 7.1 创建 App Service

推荐在 Azure Portal 创建 Windows App Service：

1. 创建资源组，例如 `mycardbase-rg`。
2. 创建 App Service Plan，操作系统选择 **Windows**，定价层选择 **Free F1**。
3. 创建 Web App，运行栈选择与项目兼容的 .NET/ASP.NET Core。部署包是自包含的，即使平台没有对应的 .NET 9 运行时也不依赖机器上的共享运行时。
4. 记下应用地址，例如 `https://mycardbase-api.azurewebsites.net`。

### 7.2 设置应用环境变量

在 Web App 的 **Settings → Environment variables → App settings** 中添加：

| 名称 | 值 |
| --- | --- |
| `ConnectionStrings__MyCardBase` | 云 PostgreSQL 的完整连接字符串，公网服务使用 `SSL Mode=Require` |
| `Authentication__ApiKey` | 与客户端相同的 API Key |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Cors__AllowedOrigins__0` | PWA 的完整 HTTPS 地址，例如 `https://mycardbase-pwa.azurestaticapps.net` |

如果需要同时允许多个前端域名，可继续添加 `Cors__AllowedOrigins__1`、`Cors__AllowedOrigins__2` 等配置项。保存环境变量会触发应用重启。

### 7.3 发布并上传服务器

在项目根目录运行现有发布脚本。它会生成适合 Windows App Service 的自包含发布目录：

```powershell
.\scripts\publish-server.ps1 `
    -Runtime win-x64 `
    -OutputDirectory publish\server-win-x64
```

将发布目录中的内容压缩（不要多包一层 `server-win-x64` 文件夹）：

```powershell
Compress-Archive `
    -Path .\publish\server-win-x64\* `
    -DestinationPath .\publish\mycardbase-server.zip `
    -Force
```

在 Azure Portal 的 Web App 中选择 **Deployment → Zip Push Deploy** 上传 `publish\mycardbase-server.zip`。也可以使用 Azure CLI：

```powershell
az webapp deploy `
    --resource-group mycardbase-rg `
    --name mycardbase-api `
    --src-path .\publish\mycardbase-server.zip `
    --type zip
```

部署完成后，在 **Log stream** 中确认应用启动。不要用本地的 `appsettings.json` 保存生产数据库密码或 API Key；Azure 环境变量会覆盖同名配置。

### 7.4 验证 API

```powershell
$apiKey = "你的API Key"
$headers = @{ "X-Api-Key" = $apiKey }

Invoke-RestMethod `
    "https://mycardbase-api.azurewebsites.net/api/health" `
    -Headers $headers
```

应返回 `status=ok` 和 `database=connected`。不带 `X-Api-Key` 必须返回 `401`。

如果返回 502 或应用无法启动，优先检查：`ConnectionStrings__MyCardBase` 是否可从公网访问、数据库是否允许 Azure 出口 IP、API Key 是否已设置，以及部署包是否直接包含 `MyCardBase.Server.exe`。

## 8. 发布手机 PWA

PWA 是独立的 Blazor WebAssembly 静态站点，不会随 API 自动发布。先把 API 地址写入 `MyCardBase.Mobile/wwwroot/appsettings.json`：

```json
{
  "ApiBaseUrl": "https://mycardbase-api.azurewebsites.net"
}
```

然后发布：

```powershell
dotnet publish .\MyCardBase.Mobile -c Release -o .\publish\mobile
```

把 `publish\mobile\wwwroot` 的内容部署到 Azure Static Web Apps、Azure Storage Static Website、Cloudflare Pages 或其他 HTTPS 静态托管服务。拿到 PWA 的 HTTPS 地址后，将它加入 API App Service 的 `Cors__AllowedOrigins__0`，保存并重启 API。

打开 PWA 地址，首次输入 API Key；验证成功后密钥保存在当前设备浏览器本地存储中。API 和 PWA 都使用 HTTPS 时，浏览器才会允许完整的 PWA 安装和安全通信。

## 9. 更新和轮换密钥

更新代码时，重新执行发布、压缩和 Zip Push Deploy 即可。轮换 API Key 时：

1. 在 Azure App Service 更新 `Authentication__ApiKey`；
2. 更新每台 Windows 客户端的 `MYCARDBASE_API_KEY`；
3. 在手机 PWA 点击“更换密钥”并输入新值；
4. 重新验证 `/api/health`。

旧密钥会立即失效。请不要把 API Key 放入 GitHub Actions 日志、启动命令、公开的 `appsettings.json` 或截图。

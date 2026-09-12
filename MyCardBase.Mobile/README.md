# MyCardBase Mobile

这是 MyCardBase 的 Blazor WebAssembly PWA 手机端。它复用 `MyCardBase.Contracts`，通过 HTTP 调用独立部署的 `MyCardBase.Server`，不会直接连接 PostgreSQL。

## 本地运行

先启动服务端：

```powershell
$env:ConnectionStrings__MyCardBase = "Host=...;Port=5432;Database=mycardbase;Username=...;Password=..."
$env:Authentication__ApiKey = "你的共享API Key"
dotnet run --project ..\MyCardBase.Server
```

再启动移动端：

```powershell
dotnet run --project .\MyCardBase.Mobile
```

本地开发默认请求 `http://127.0.0.1:5080`。发布包中的 `wwwroot/appsettings.json` 必须填写线上 API 地址；手机浏览器中的 `127.0.0.1` 或 `localhost` 指向手机本身，不是运行服务端的电脑。如果移动端和服务端分开运行，或手机需要访问另一台电脑，请在 `wwwroot/appsettings.json` 设置：

```json
{
  "ApiBaseUrl": "https://你的服务器域名"
}
```

手机访问时，`ApiBaseUrl` 必须填写手机可以访问的服务器地址，例如服务器的 Tailscale 地址；服务端也必须监听该网卡，而不是只监听 `127.0.0.1`。跨域部署时需要在服务端增加仅允许移动端域名的 CORS 策略。

服务端的 `Cors:AllowedOrigins` 已默认允许本地开发端口 `5171` 和 `7252`。如果把 PWA 部署到其他域名，请把该域名加入白名单后再发布。

PWA 首次连接时会要求输入 API Key，并通过 `X-Api-Key` 请求头发送。密钥保存在当前站点的浏览器本地存储中，不会写入 `wwwroot/appsettings.json` 或发布文件。顶部的“更换密钥”按钮可以清除本机密钥。

这是适合个人或小范围共享的单一共享密钥方案，不提供独立用户身份、权限分级或密钥撤销。如果 PWA 面向不受信任的公众，应改用 Microsoft Entra ID、OIDC 或其他正式用户认证。

## 发布 PWA

```powershell
dotnet publish .\MyCardBase.Mobile -c Release
```

发布目录中的静态文件可由 ASP.NET Core、Nginx 或其他静态文件服务器托管。使用 HTTPS 后，用户可以在 Android 或 iPhone 浏览器中选择“添加到主屏幕”。

当前首版包含卡片搜索、类型筛选、图片网格、库存明细编辑和存放位置移动；Excel 批量导入仍建议使用 Windows 客户端。

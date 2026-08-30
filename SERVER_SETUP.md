# MyCardBase PostgreSQL 多终端部署

当前结构为：

```text
电脑客户端 --> 电脑本地 MyCardBase.Server --\
                                              --> 常开电脑上的 PostgreSQL
手机客户端 --> 手机本地后端 ---------------/
```

每个终端运行自己的本地后端，并配置同一个 PostgreSQL 连接字符串。应用不需要用户登录，但 PostgreSQL 必须使用数据库账号和密码。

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

每个终端都设置相同的 PostgreSQL 连接字符串：

```powershell
$env:ConnectionStrings__MyCardBase = "Host=常开电脑的Tailscale地址;Port=5432;Database=mycardbase;Username=mycardbase_app;Password=你的密码;SSL Mode=Prefer"
```

然后在该终端启动本地后端：

```powershell
dotnet run --project .\MyCardBase.Server --configuration Release
```

本地健康检查：

```powershell
Invoke-RestMethod http://127.0.0.1:5080/api/health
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

## 5. 正式保存连接字符串

不要把密码写进 Git 仓库中的 `appsettings.json`。Windows 上可以使用用户级环境变量：

```powershell
[Environment]::SetEnvironmentVariable(
    "ConnectionStrings__MyCardBase",
    "Host=常开电脑的Tailscale地址;Port=5432;Database=mycardbase;Username=mycardbase_app;Password=你的密码;SSL Mode=Prefer",
    "User")
```

设置后重新打开终端或重新启动本地后端。

## 6. 云 PostgreSQL

如果以后将 PostgreSQL 放到 Supabase、腾讯云或其他云服务，只需要更换每个终端的 `ConnectionStrings__MyCardBase`。公网云数据库应使用服务商提供的 SSL 配置，通常设置为：

```text
SSL Mode=Require
```

应用代码和 API 不需要再次迁移。

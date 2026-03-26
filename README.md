# HotreloadWebApplication

ASP.NET Core 热重载库 - 支持动态加载和卸载模块，无需重启应用程序。

## 功能特性

- 🔥 **热重载支持** - 动态加载/卸载 DLL 模块，无需重启应用
- 🔄 **自动路由更新** - 模块变更时自动重建路由表
- 🔒 **安全验证** - 支持 HMAC-SHA256 签名验证，防止未授权访问
- 📦 **版本管理** - 基于版本前缀的模块隔离和管理
- 🚀 **高性能缓存** - LRU 缓存机制优化路由匹配性能
- 💾 **持久化存储** - 自动保存/恢复模块加载状态
- 🎯 **优雅卸载** - 等待请求处理完成后再卸载模块

## 缺陷与不足

### ⚠️ 已知缺陷

1. **内存泄漏风险**
   - AssemblyLoadContext 卸载依赖 .NET 的垃圾回收机制，在某些情况下可能无法及时释放
   - 模块中持有的静态引用会阻止 ALC 被回收
   - 长时间运行的应用可能需要定期重启以彻底清理内存

2. **路由匹配性能开销**
   - 每次请求都需要遍历已加载模块进行路径匹配
   - 虽然启用了缓存，但缓存未命中时仍有性能损耗
   - 大量模块（>100 个版本）时匹配性能显著下降

3. **并发控制限制**
   - 模块加载/卸载时使用全局锁，高并发场景下可能成为瓶颈
   - 缓存更新使用读写锁，写操作会阻塞所有读操作
   - 路由重建期间可能导致短暂请求延迟

4. **依赖冲突问题**
   - 不同版本模块依赖同一程序集的不同版本时会发生冲突
   - .NET 的程序集加载机制可能导致依赖污染
   - 需要手动管理依赖隔离或使用依赖注入解决

5. **Razor 页面支持限制**
   - Razor 页面的热重载支持不如控制器完善
   - 某些 Razor 特性（如视图组件、TagHelpers）可能需要额外配置
   - 页面模型绑定在热重载后可能需要刷新浏览器
   - 不支持动态编译Razor 页面，只支持编译好的dll
### 📋 不足之处

1. **缺少版本依赖管理**
   - 没有自动检测模块依赖关系的机制
   - 卸载模块时不会检查其他模块是否依赖它
   - 需要调用方手动管理版本依赖顺序

2. **缺少回滚机制**
   - 加载失败时不会自动回滚到上一个稳定版本
   - 需要调用方实现版本回滚逻辑
   - 没有蓝绿部署或金丝雀发布支持

3. **监控和诊断不足**
   - 缺少详细的性能指标和监控数据
   - 没有内置的健康检查端点
   - 日志记录不够详细，排查问题困难

4. **配置复杂度**
   - 配置选项较多，初次使用门槛较高
   - 某些配置项（如缓存大小）需要根据实际场景调优
   - 缺少配置验证和默认值推荐

5. **测试覆盖不足**
   - 缺少单元测试和集成测试
   - 边界场景（如并发加载、网络故障）测试不充分
   - 没有性能基准测试

## 注意事项

### 🔴 重要提醒

1. **生产环境使用**
   - ⚠️ **建议配置授权策略** (`AuthorizationPolicy`) 限制访问
   - ⚠️ 热重载 API 端点不应暴露在公网

2. **模块开发规范**
   - 模块 DLL 路径必须使用**绝对路径**
   - 版本前缀必须**唯一**且**不包含斜杠**
   - 模块应避免使用静态字段保存状态
   - 实现 `IHotModule` 接口及时释放资源
   - 不要在模块中持有跨模块的引用

3. **卸载限制**
   - 正在处理请求的模块无法立即卸载
   - 卸载超时时间 (`DrainWaitSeconds`) 内请求未完成会强制卸载
   - 强制卸载可能导致正在处理的请求失败
   - 建议先停止流量再卸载模块

4. **性能调优**
   - 路由数量 < 2000 时建议关闭缓存 (`EnableCache = false`)
   - 缓存大小根据内存限制调整，默认 100000 条目
   - 高并发场景增加 `WaitRouteTimeout` 避免路由更新阻塞
   - 定期监控内存使用情况

5. **文件锁定**
   - DLL 文件加载后会被占用，无法直接覆盖
   - 更新模块需要加载新版本后卸载旧版本
   - 卸载后文件锁可能不会立即释放（依赖 GC）
   - 建议使用版本化目录结构（如 `/v1/module.dll`, `/v2/module.dll`）

### 📝 使用建议

1. **版本管理策略**
   ```
   推荐目录结构：
   /modules/
     /v1.0.0/
       module.dll
     /v1.1.0/
       module.dll
     /v2.0.0/
       module.dll
   ```

2. **加载顺序**
   - 先加载新版本，确认成功后再卸载旧版本
   - 使用事务性操作确保原子性
   - 记录每次加载/卸载的操作日志

3. **错误处理**
   - 捕获 `LoadModule` 异常并记录详细日志
   - 检查响应中的 `errors` 数组
   - 实现重试机制处理临时故障

4. **监控指标**
   - 已加载模块数量
   - 卸载中模块数量（`/unloadinginfo`）
   - 内存使用情况（特别是 ALC 相关内存）
   - 请求延迟和错误率

5. **备份策略**
   - 定期备份 `hotreload_models.json` 文件
   - 保留历史版本 DLL 文件以便回滚
   - 记录版本变更历史

## 技术栈

- **.NET 8.0**
- **ASP.NET Core MVC & Razor Pages**
- **AssemblyLoadContext** - 可收集的加载上下文支持模块卸载
- **C# 14**

## 安装

### 1. 项目引用

在您的 ASP.NET Core 项目中添加引用：

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <ItemGroup>
    <ProjectReference Include="HotreloadWebApplication\HotreloadWebApplication.csproj" />
  </ItemGroup>
</Project>
```

### 2. 配置服务

在 `Program.cs` 或 `Startup.cs` 中配置：

```csharp
var builder = WebApplication.CreateBuilder(args);

// 添加 MVC 或 Razor Pages 服务
builder.Services.AddControllers();
// 或者
// builder.Services.AddControllersWithViews();
// builder.Services.AddRazorPages();

// 添加热重载服务（必须在 AddControllers 之后）
builder.Services.AddHotReload(options =>
{
    options.RoutePrefix = "_hotreload";           // API 路由前缀
    options.EnableValidateSignature = true;       // 启用签名验证
    options.Secret = "your-secret-key";           // HMAC 签名密钥
    options.MaxSkewSeconds = 10;                  // 时间戳偏移容忍度（秒）
    options.DrainWaitSeconds = 30;                // 卸载等待时间（秒）
    options.ModelInfoPath = "hotreload_models.json"; // 模块信息存储路径
    options.EnableCache = true;                   // 启用路由缓存
    options.MaxCacheSize = 100000;                // 最大缓存条目数
    options.AutoEnableCache = true;               // 自动根据路由数量启用缓存
    options.AutoEnableCacheRouteSize = 2000;      // 自动启用缓存的路由阈值
    options.WaitRouteTimeout = 2000;              // 路由更新超时（毫秒）
    options.AuthorizationPolicy = "HotReloadPolicy"; // 授权策略名称（可选）
});

var app = builder.Build();

// 使用热重载中间件（必须在 UseRouting 之前）
app.UseHotReload();

app.UseRouting();
app.UseAuthorization();
app.MapControllers();

app.Run();
```

## 使用指南

### API 端点

热重载 API 默认挂载在 `/_hotreload` 路径下（可通过 `RoutePrefix` 配置）：

#### 1. 加载/卸载模块

**端点**: `POST /_hotreload/load`

**请求体**:
```json
[
  {
    "Path": "/path/v2/module.dll",
    "Version": "v2",
    "LoadType": "load",
    "Timestamp": "1234567890",
    "Signature": "hmac-signature"
  },
  {
    "Path": "/path/v1/old.dll",
    "Version": "v1",
    "LoadType": "unload",
    "Timestamp": "1234567890",
    "Signature": "hmac-signature"
  }
]
```

**参数说明**:
- `Path`: DLL 文件的完整路径
- `Version`: 版本前缀（唯一标识，建议使用语义化版本号）
- `LoadType`: `"load"` 或 `"unload"`
- `Timestamp`: Unix 时间戳（用于防重放攻击）
- `Signature`: HMAC-SHA256 签名

**响应示例**:
```json
{
  "code": 1,
  "msg": "模块加载成功",
  "errors": []
}
```

#### 2. 查看已加载模块

**端点**: `GET /_hotreload/list`

**响应示例**:
```json
{
  "RoutePrefix": "_hotreload",
  "EnableValidateSignature": true,
  "MaxCacheSize": 100000,
  "EnableCache": true,
  "AutoEnableCache": true,
  "AutoEnableCacheRouteSize": 2000,
  "MaxSkewSeconds": 10,
  "DrainWaitSeconds": 30,
  "WaitRouteTimeout": 2000,
  "AuthorizationPolicy": null,
  "mods": [
    {
      "VersionPrefix": "v2",
      "Assembly": "MyModule",
      "FilePath": "/path/v2/module.dll"
    }
  ]
}
```

#### 3. 查看卸载中的模块

**端点**: `GET /_hotreload/unloadinginfo`

**响应示例**:
```json
[
  "2024-01-01T12:00:00.0000000Z ALC Name: hot-xxx, VersionPrefix: v1, FilePath: /path/v1/old.dll"
]
```

#### 4. 查看所有路由

**端点**: `GET /_hotreload/allroutes`

**响应示例**:
```json
{
  "total": 50,
  "routes": [
    "/api/values",
    "/api/users/{id}",
    ...
  ]
}
```

### 签名生成示例

如果启用了签名验证，客户端需要生成 HMAC-SHA256 签名：

```csharp
using System.Security.Cryptography;
using System.Text;

public string GenerateSignature(string path, string timestamp, string secret)
{
    var payload = path + "|" + timestamp;
    using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
    var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
    return Convert.ToHexString(hash).ToLowerInvariant();
}

// 使用示例
var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
var signature = GenerateSignature("/path/to/module.dll", timestamp, "your-secret-key");
```

### 创建热模块（可选）

模块可以实现 `IHotModule` 接口以便在卸载时执行清理逻辑：

```csharp
using HotreloadWebApplication;

public class MyHotModule : IHotModule
{
    private readonly ILogger<MyHotModule> _logger;
    
    public MyHotModule(ILogger<MyHotModule> logger)
    {
        _logger = logger;
        _logger.LogInformation("MyHotModule initialized");
    }
    
    public void Dispose()
    {
        _logger.LogInformation("MyHotModule disposing");
        // 清理资源
    }
}
```

## 配置选项

| 选项 | 类型 | 默认值 | 说明 |
|------|------|--------|------|
| `RoutePrefix` | string | `"_hotreload"` | 热重载 API 的路由前缀 |
| `AuthorizationPolicy` | string | `null` | 授权策略名称 |
| `EnableValidateSignature` | bool | `false` | 是否启用签名验证 |
| `Secret` | string | `null` | HMAC 签名密钥（必须配置） |
| `MaxSkewSeconds` | int | `10` | 时间戳偏移容忍度（秒） |
| `DrainWaitSeconds` | int | `30` | 卸载时等待请求完成的超时时间 |
| `ModelInfoPath` | string | `"hotreload_models.json"` | 模块信息持久化文件路径 |
| `MaxCacheSize` | int | `100000` | 路由缓存最大条目数 |
| `EnableCache` | bool | `false` | 是否启用路由缓存 |
| `AutoEnableCache` | bool | `true` | 是否根据路由数量自动启用缓存 |
| `AutoEnableCacheRouteSize` | int | `2000` | 自动启用缓存的路由数量阈值 |
| `WaitRouteTimeout` | int | `2000` | 等待路由更新的超时时间（毫秒） |

## 架构说明

### 核心组件

1. **HotReloadService** - 热重载核心服务，提供模块加载/卸载功能
2. **VersionedAssemblyManager** - 管理已加载模块的版本和生命周期
3. **VersionPrefixMiddleware** - 请求路径版本前缀处理中间件
4. **HotReloadController** - 提供热重载 API 端点
5. **AllRouteProvider** - 路由信息提供和更新
6. **HotReloadSecurityService** - HMAC 签名验证服务
7. **HotReloadChangeProvider** - 通知 ASP.NET Core 重建路由表

### 工作流程

1. **加载模块**:
   - 接收加载请求 → 验证签名 → 创建 AssemblyLoadContext → 加载 DLL → 注册到 MVC → 触发路由重建

2. **请求处理**:
   - 请求进入 → 中间件剥离版本前缀 → 路由匹配 → 控制器/页面执行 → 恢复请求计数

3. **卸载模块**:
   - 接收卸载请求 → 标记为卸载中 → 等待请求完成 → 从 MVC 移除 → 释放资源 → 卸载 AssemblyLoadContext

## 安全建议
 
1. **限制访问** - 使用 `AuthorizationPolicy` 限制只有授权用户可以调用热重载 API
2. **监控日志** - 定期检查热重载相关日志，发现异常行为

## 最佳实践

1. **版本命名** - 使用语义化版本号（如 `v1`）或时间戳作为版本前缀
2. **模块设计** - 模块应尽量轻量，避免持有大量资源或状态
3. **优雅卸载** - 合理设置 `DrainWaitSeconds`，确保请求能正常完成
4. **缓存调优** - 根据实际路由数量调整 `MaxCacheSize` 和 `AutoEnableCacheRouteSize`
5. **错误处理** - 加载模块时捕获异常并记录日志

## 故障排查

### 模块加载失败

- 检查 DLL 路径是否正确
- 检查 DLL 是否已被其他进程占用
- 查看日志中的详细错误信息

### 路由不生效

- 确认 `UseHotReload()` 在 `UseRouting()` 之前调用
- 确认 `AddHotReload()` 在 `AddControllers()` 之后调用
- 检查版本前缀是否正确配置

### 模块无法卸载

- 检查是否有正在处理的请求（查看 `ActiveRequests`）
- 查看 `/_hotreload/unloadinginfo` 了解卸载状态
- 增加 `DrainWaitSeconds` 配置

## 示例项目



## 许可证

本项目采用 MIT 许可证。

## 更新日志

### v1.0.0
- 初始版本
- 支持热加载/卸载模块
- 支持路由自动更新
- 支持签名验证
- 支持模块状态持久化

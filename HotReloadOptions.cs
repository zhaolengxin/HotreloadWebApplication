namespace HotreloadWebApplication;

/// <summary>
/// 热重载选项配置类，包含启用签名验证、共享密钥、时间戳偏移、API密钥、JWT配置等选项
/// </summary>
public class HotReloadOptions
{
     
    /// <summary>
    /// 热重载 API 路由前缀，默认值为 "_hotreload"
    /// </summary>
    public string RoutePrefix { get; set; } = "_hotreload";

    /// <summary>
    /// 热重载 API 授权策略名称，如果设置则使用该策略进行授权
    /// </summary>
    public string? AuthorizationPolicy { get; set; }
     
    /// <summary>
    /// 是否启用签名验证，启用后将验证请求的路径、时间戳和签名以确保安全性
    /// </summary>
    public bool EnableValidateSignature { get; set; }

    /// <summary>
    /// 签名验证的共享密钥，必须在appsettings或环境变量HOTRELOAD__SECRET中配置，用于生成和验证HMAC签名以保护热重载接口不被未授权访问
    /// </summary>
    // Shared secret for HMAC signature (must be configured in appsettings or env HOTRELOAD__SECRET)
    public string? Secret { get; set; }
    /// <summary>
    /// 时间戳偏移的最大允许值（秒），用于验证请求中的时间戳以防止重放攻击，默认值为10秒
    /// </summary>
    // Maximum allowed timestamp age in seconds
    public int MaxSkewSeconds { get; set; } = 10;
     

    /// <summary>
    /// 卸载模块时的优雅等待时间（秒），在强制卸载之前等待正在处理的请求完成，默认值为30秒
    /// </summary>
    // Graceful drain wait seconds before forcing unload
    public int DrainWaitSeconds { get; set; } = 30;
     
    /// <summary>
    /// 热重载模型信息的存储路径，默认值为"hotreload_models.json"，用于保存当前已加载模块的信息以便在应用重启后恢复状态
    /// </summary>
    public string ModelInfoPath { get; set; } = "hotreload_models.json";

    /// <summary>
    /// 缓存最大值,用于限制缓存的大小以避免内存过度使用，默认值为100000
    /// </summary>
    public int MaxCacheSize { get; set; } = 100000;

    /// <summary>
    /// 是否启用缓存，启用后将缓存请求路径和热重载模块的信息以提高性能，但可能会增加内存使用，默认值为false
    /// </summary>
    public bool EnableCache { get; set; }

    /// <summary>
    /// 等待路由更新的超时时间（毫秒），在热重载后等待路由更新完成的最大时间，默认值为2000毫秒，如果路由更新未完成则继续处理请求以避免长时间阻塞
    /// </summary>
    public int WaitRouteTimeout { get; set; } = 2000;

    /// <summary>
    /// 是否自动启用缓存，如果启用后将根据路由总数自动启用缓存以提高性能，默认值为true，如果不需要缓存可以设置为false以节省内存使用
    /// </summary>
    public bool AutoEnableCache { get; set; } = true;

    /// <summary>
    /// 自动启用缓存的路由大小阈值，只有当路由总数超过该值时才会自动启用缓存，默认值为2000，如果路由数量较少可以设置为较大的值以避免不必要的缓存开销
    /// </summary>
    public int AutoEnableCacheRouteSize { get; set; } = 2000;
}

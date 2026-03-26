namespace HotreloadWebApplication;

/// <summary>
/// 版本前缀中间件，负责在请求进入路由匹配之前，检查请求路径是否包含已加载模块的版本前缀，如果包含则将其剥离并存储原始路径，以便后续路由匹配和模块卸载时使用，
/// 必须在app.UseRouting()路由中间件之前注册，以确保路由匹配时使用的是剥离版本前缀后的路径，同时也要确保在模块卸载时能够正确识别和处理正在处理的请求。
/// </summary>
// Middleware that strips version prefix from request path if matches loaded modules
internal class VersionPrefixMiddleware
{
    private readonly RequestDelegate _next;
    private readonly VersionedAssemblyManager _manager;
    private readonly AllRouteProvider _allRoute;
    public VersionPrefixMiddleware(RequestDelegate next, VersionedAssemblyManager manager, AllRouteProvider allRoute)
    {
        _next = next;
        _manager = manager;
        _allRoute = allRoute;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        var httpmethod = context.Request.Method;
        VersionedAssemblyManager.LoadedModule mod = null;

        try
        {
            // 只在有扩展名时跳过（静态文件等）
            if (!string.IsNullOrEmpty(path) && string.IsNullOrEmpty(Path.GetExtension(path)) && _allRoute.UpdateRoutes())
            {
                mod = _manager.MatchModule(path, httpmethod);
                if (mod != null)
                {
                    Interlocked.Increment(ref mod.ActiveRequests);
                    var prefix = mod.VersionPrefix;
                    var newPath = "/" + prefix + path;
                    context.Request.Path = newPath;
                }
            }
            await _next(context);
        }
        finally
        {
            if (mod != null)
                Interlocked.Decrement(ref mod.ActiveRequests);
        }
    }
}

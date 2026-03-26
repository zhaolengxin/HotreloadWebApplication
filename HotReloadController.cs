using Microsoft.AspNetCore.Mvc;


namespace HotreloadWebApplication;

[ApiController]
public class HotReloadController : ControllerBase
{
    private readonly HotReloadService _svc;
    private readonly HotReloadSecurityService _sec;
    private readonly AllRouteProvider _actioncollectionProvider;
    private readonly HotReloadOptions _options;
    public HotReloadController(HotReloadService svc, HotReloadSecurityService sec, AllRouteProvider manager, HotReloadOptions options)
    {
        _svc = svc;
        _sec = sec;
        _actioncollectionProvider = manager;
        _options = options;
    }

    bool Validate(string path, string timestamp, string signature)
    {
        return _sec.ValidateSignature(path ?? string.Empty, timestamp ?? string.Empty, signature ?? string.Empty);
    }

    [HttpPost("load")]

    public IActionResult Load([FromBody] HotLoadRequest[] reqs)
    {
        if (reqs == null || reqs.Length == 0) return Ok(new HotLoadResponse(0, "参数为空", null));

        List<HotLoadRequest> loadRequests = new List<HotLoadRequest>();
        List<HotLoadRequest> unloadRequests = new List<HotLoadRequest>();

        foreach (HotLoadRequest req in reqs)
        {
            if (string.IsNullOrEmpty(req.Path) || string.IsNullOrEmpty(req.Version) || string.IsNullOrEmpty(req.LoadType))
                return Ok(new HotLoadResponse(0, "加载的dll路径Path、版本号Version、加载类型LoadType不能为空！", new List<HotLoadResponseError>() { new HotLoadResponseError(req.Path, req.Version, "") }));

            if (!Validate(req.Path, req.Timestamp, req.Signature))
                return Ok(new HotLoadResponse(0, "签名验证失败！", new List<HotLoadResponseError>() { new HotLoadResponseError(req.Path, req.Version, "") }));

            if ("unload".Equals(req.LoadType, StringComparison.OrdinalIgnoreCase))
                unloadRequests.Add(req);
            else
                loadRequests.Add(req);

        }
        return Ok(_svc.LoadModule(loadRequests, unloadRequests));
    }


    [HttpGet("list")]
    public IActionResult List()
    {
        var mods = _svc.GetModules().Select(m => new { m.VersionPrefix, Assembly = m.Assembly.GetName().Name, m.FilePath });
        return Ok(new {
            _options.RoutePrefix,
            _options.AuthorizationPolicy,
            _options.AutoEnableCache,
            _options.AutoEnableCacheRouteSize,
            _options.EnableCache,
            _options.MaxCacheSize,             
            _options.MaxSkewSeconds,
            _options.DrainWaitSeconds,
            _options.WaitRouteTimeout,
            mods });
    }

    [HttpGet("unloadinginfo")]
    public IActionResult UnloadingInfo()
    {
        return Ok(_svc.UnLoadingALC);
    }

    [HttpGet("allroutes")]

    public IActionResult Get()
    {
        List<string> routes = _actioncollectionProvider.GetAllRoutes();
        return Ok(new { total = routes.Count, routes = routes });
    }

}




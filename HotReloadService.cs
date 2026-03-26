using static HotreloadWebApplication.VersionedAssemblyManager;

namespace HotreloadWebApplication;

/// <summary>
/// 热重载服务，提供加载和卸载模块的功能，并在模块变更时通知ASP.NET Core重新构建路由表
/// </summary>
public class HotReloadService
{
    private readonly VersionedAssemblyManager _manager;
    private readonly HotReloadChangeProvider _changeProvider;
    private readonly ILogger<HotReloadService> _logger;
    

    public HotReloadService(
        VersionedAssemblyManager manager,
        HotReloadChangeProvider changeProvider,        
        ILogger<HotReloadService> logger
         )
    {
        _manager = manager;
        _changeProvider = changeProvider;
        _logger = logger;        
    }
    /// <summary>
    /// 加载新模块并触发ASP.NET Core的变更通知，使其重新构建路由表以识别新模块中的控制器和页面
    /// </summary>
    /// <param name="path"></param>
    /// <param name="versionPrefix"></param>
    /// <returns></returns>
    // Load new module from path and trigger change
    public HotLoadResponse LoadModule(List<HotLoadRequest> loadRequests, List<HotLoadRequest> unloadRequests)
    {
        bool hasok = false;

        int code = 0;
        string msg = "";
        var errors = new List<HotLoadResponseError>();
        List<Task> tasks = new List<Task>();

        if (unloadRequests != null)
        {
            List<LoadedModule> loadedModules = new List<LoadedModule>();

            foreach (HotLoadRequest req in unloadRequests)
            {
                string path = Path.GetFullPath(req.Path.Trim());
                string prefix = req.Version.Trim();
                var found = _manager.Modules.FirstOrDefault(m => m.VersionPrefix.Equals(prefix, StringComparison.OrdinalIgnoreCase) && m.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
                if (found != null)
                {
                    loadedModules.Add(found);
                }
            }

            foreach (var mod in loadedModules)
            {
                tasks.Add(Task.Run(() => _manager.UnloadModule(mod, false)));
                hasok = true;
            }
        }


        if (loadRequests != null)
        {
            foreach (HotLoadRequest req in loadRequests)
            {
                try
                {
                    var mod = _manager.LoadModule(req.Path, req.Version, false);
                    if (mod == null)
                        errors.Add(new HotLoadResponseError(req.Path, req.Version, "未知错误"));
                    else
                        hasok = true;
                }
                catch (Exception ex)
                {
                    errors.Add(new HotLoadResponseError(req.Path, req.Version, ex.Message));
                }
            }
        }




        if (hasok)
        {
            if (tasks.Count > 0)
                Task.WaitAll(tasks.ToArray());

            _manager.SaveModelInfo();
            // trigger action descriptor rebuild
            _changeProvider.NotifyChange();
            _logger.LogInformation("Module loaded and change notified");
        }
        code = hasok ? 1 : 0;
        msg = hasok ? errors.Count == 0 ? "模块加载成功" : "模块加载部分成功" : "模块加载失败";
        HotLoadResponse loadResponse = new HotLoadResponse(code, msg, errors);
        return loadResponse;
    }

    /// <summary>
    /// 当前已加载的模块列表
    /// </summary>
    /// <returns></returns>
    public IReadOnlyList<VersionedAssemblyManager.LoadedModule> GetModules() => _manager.Modules;
    /// <summary>
    /// 卸载中的模块列表（正在处理请求的模块无法卸载）
    /// </summary>
    public string[] UnLoadingALC
    {
        get
        {
            return _manager.UnloadingALCInfo;
        }
    }


}
// Request DTOs must be public so MVC model binding can access them for public actions
public record HotLoadRequest(string Path, string Version, string LoadType, string Timestamp, string Signature);

public record HotLoadResponseError(string Path, string Version, string Msg);
public record HotLoadResponse(int code, string msg, List<HotLoadResponseError> errors);

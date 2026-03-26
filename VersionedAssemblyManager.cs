using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Routing.Template;

namespace HotreloadWebApplication;

/// <summary>
/// 从文件加载程序集并跟踪已加载模块的管理器，支持版本前缀和请求匹配功能
/// </summary>
// Manage loading/unloading assemblies with versions and tracking parts
public class VersionedAssemblyManager
{
    private readonly ILogger<VersionedAssemblyManager> _logger;
    private readonly ApplicationPartManager _partManager;

    private readonly IServiceProvider _serviceProvider;
    private readonly HotReloadOptions _opts;



    public VersionedAssemblyManager(ILogger<VersionedAssemblyManager> logger, ApplicationPartManager partManager, IServiceProvider serviceProvider, HotReloadOptions opts)
    {
        _logger = logger;
        _partManager = partManager;

        _serviceProvider = serviceProvider;
        _opts = opts;
        LoadModelInfo();
    }
    /// <summary>
    /// 加载的模块信息，包括版本前缀、加载时间、AssemblyLoadContext、Assembly、ApplicationPart、文件路径等，以及匹配请求的功能
    /// </summary>
    // Track a loaded module and resources to cleanup
    public class LoadedModule
    {
        /// <summary>
        /// 版本前缀，用于请求匹配，必须唯一且不包含斜杠，建议使用语义化版本号或时间戳等格式，便于管理和识别不同版本的模块
        /// </summary>
        public string VersionPrefix { get; init; }
        /// <summary>
        /// 加载时间，记录模块的加载时间，便于监控和管理模块的生命周期，可以用于判断模块的老化程度或卸载时的优先级等场景
        /// </summary>
        public DateTimeOffset LoadDateTime { get; init; }
        /// <summary>
        /// 隔离的 AssemblyLoadContext，每个模块使用独立的 ALC 进行加载，便于卸载和版本管理，ALC 的名称包含版本前缀和唯一标识，便于调试和监控
        /// </summary>
        public AssemblyLoadContext LoadContext { get; init; }
        /// <summary>
        /// 加载的程序集，直接从 ALC 获取，便于反射和调用模块中的类型和成员，注意不要直接使用 Assembly.Load 等全局加载方法，以免污染默认上下文
        /// </summary>
        public Assembly Assembly { get; init; }
        /// <summary>
        /// 加载的 ApplicationPart，供 MVC 识别控制器和页面使用，注意在卸载时要从 ApplicationPartManager 中移除，以免 MVC 继续引用已卸载的模块导致错误
        /// </summary>
        public AssemblyPart? Part { get; set; }
        /// <summary>
        /// 加载的 CompiledRazorAssemblyPart，供 MVC 识别 Razor 页面使用，注意在卸载时要从 ApplicationPartManager 中移除，以免 MVC 继续引用已卸载的模块导致错误
        /// </summary>
        public CompiledRazorAssemblyPart? Part2 { get; set; }

        /// <summary>
        /// IHotModule 实例列表，模块中实现了 IHotModule 接口的类型会被实例化并添加到这个列表中，便于在卸载时调用 Dispose 方法进行资源清理，注意模块实例应该尽量轻量级，避免持有大量资源或状态，以免影响卸载效率和稳定性
        /// </summary>
        public List<IDisposable> ModuleInstances { get; } = new();
        /// <summary>
        /// 记录当前正在处理请求的数量，供卸载时进行优雅等待使用，在卸载模块之前会检查 ActiveRequests 是否为 0，如果不为 0 则等待一段时间让正在处理的请求完成，避免强制卸载导致请求失败或数据丢失，注意在请求开始时增加 ActiveRequests，在请求结束时减少 ActiveRequests，确保计数的准确性和线程安全性，可以使用 Interlocked.Increment/Decrement 来操作这个计数器以避免竞争条件。
        /// </summary>
        // Track active requests to enable graceful draining
        public int ActiveRequests;
        /// <summary>
        /// Assembly file path, used for matching and unloading. Must be full path for uniqueness. Not used for loading (already loaded in LoadContext).
        /// </summary>
        public string FilePath { get; init; }

        /// <summary>
        /// 路由模板匹配器列表，供请求匹配使用，每个 LoadedModule 可以有多个路由模板匹配器，支持不同的 HTTP 方法和路径模式，便于灵活地匹配请求到不同版本的模块，注意在卸载时要清除这个列表，以免继续使用已卸载模块的匹配器导致错误
        /// </summary>
        public List<LoadedModuleTemplateMatcher> TemplateMatchers { get; } = new();


        /// <summary>
        /// 清除路由模板匹配器列表和匹配缓存，在模块卸载时调用，确保卸载后不再使用已卸载模块的匹配器进行请求匹配，避免错误和资源泄漏
        /// </summary>
        public void ClearMatchers()
        {
            TemplateMatchers.Clear();
            //_matchCache.Clear();
        }
        private static readonly ThreadLocal<RouteValueDictionary> _tmp = new ThreadLocal<RouteValueDictionary>(() => new RouteValueDictionary());
        /// <summary>
        /// 验证请求路径和 HTTP 方法是否匹配当前模块的路由模板匹配器列表，使用缓存优化匹配性能，避免重复计算相同路径和方法的匹配结果，注意在匹配时要考虑版本前缀和路径的组合，以及 HTTP 方法的限制，确保匹配的准确性和效率。匹配成功返回 true，否则返回 false。
        /// </summary>
        /// <param name="path"></param>
        /// <param name="httpmethod"></param>
        /// <returns></returns>
        public bool MatchPath(string path, string httpmethod)
        {
            string lp = "/" + VersionPrefix + path;
            var tmp = _tmp.Value;
            tmp.Clear();
            foreach (var m in TemplateMatchers)
            {
                if (!m.MatcheHttpMethod(httpmethod))
                    continue;

                if (m.Matcher.TryMatch(lp, tmp))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 简要的 ALC 信息字符串，包含 ALC 名称、版本前缀和文件路径，供日志记录和监控使用，便于识别和区分不同模块的 ALC，尤其是在卸载时记录正在卸载的 ALC 信息，以便后续分析和调试
        /// </summary>
        public string ALCInfo
        {
            get
            {
                return $"ALC Name: {LoadContext.Name}, VersionPrefix: {VersionPrefix}, FilePath: {FilePath}";
            }
        }
    }

    /// <summary>
    /// 路由模板匹配器信息，包含 HTTP 方法限制和 TemplateMatcher 实例，供 LoadedModule 使用，便于在 MatchesPath 方法中进行请求匹配，注意 HTTP 方法限制可以是一个数组，支持多个方法的匹配，例如 ["GET", "POST"] 表示只匹配 GET 和 POST 请求，如果为空或 null 则表示匹配所有方法。TemplateMatcher 是 ASP.NET Core 提供的一个类，用于根据路由模板和请求路径进行匹配，使用时需要提供一个 RouteTemplate 实例和一个 IRouteConstraintResolver 实例，可以通过 TemplateParser.ParseTemplate 方法解析路由模板字符串来创建 RouteTemplate 实例。
    /// </summary>
    public class LoadedModuleTemplateMatcher
    {
        /// <summary>
        /// 允许的 HTTP 方法列表，如果不为空则只匹配这些方法的请求，如果为空或 null 则匹配所有方法，注意在 MatchesPath 方法中要先检查 HTTP 方法是否匹配，再进行路径匹配，以提高匹配效率和准确性。
        /// </summary>
        public string[] HttpMethod { get; set; }
        /// <summary>
        /// 路由模板匹配器实例，用于根据路由模板和请求路径进行匹配，注意在创建这个实例时需要提供一个 RouteTemplate 实例和一个 IRouteConstraintResolver 实例，可以通过 TemplateParser.ParseTemplate 方法解析路由模板字符串来创建 RouteTemplate 实例。这个 Matcher 实例会在 LoadedModule 的 MatchesPath 方法中被调用来验证请求路径是否匹配当前模块的路由模板。
        /// </summary>
        public TemplateMatcher Matcher { get; set; }
        /// <summary>
        /// 验证请求的 HTTP 方法是否匹配当前模板匹配器的限制，如果 HttpMethod 属性不为空且不包含请求的 HTTP 方法，则返回 false，否则返回 true，表示匹配成功。这个方法在 LoadedModule 的 MatchesPath 方法中被调用，以提高匹配效率和准确性，避免在路径匹配之前进行不必要的计算。
        /// </summary>
        /// <param name="httpmethod"></param>
        /// <returns></returns>
        public bool MatcheHttpMethod(string httpmethod)
        {
            if (HttpMethod != null && HttpMethod.Length > 0 && !HttpMethod.Contains(httpmethod))
                return false;
            return true;
        }
    }

    // 使用 ConcurrentDictionary 避免锁
    private readonly ConcurrentDictionary<string, CacheEntry> _matchCache = new();

    class CacheEntry
    {
        public LoadedModule Module { get; set; }
        public DateTime LastAccessTime { get; set; }
        public LinkedListNode<string> Node { get; set; }
    }
    // LRU 链表（存储 key）
    private readonly LinkedList<string> _accessOrder = new();
    // 保护 LRU 操作的锁
    private readonly ReaderWriterLockSlim _rwLock = new();  // 读写锁
    /// <summary>
    /// 验证请求路径和 HTTP 方法是否匹配已加载模块的路由模板匹配器列表，返回匹配的 LoadedModule 实例，如果没有匹配的模块则返回 null，使用缓存优化匹配性能，避免重复计算相同路径和方法的匹配结果，注意在匹配时要考虑版本前缀和路径的组合，以及 HTTP 方法的限制，确保匹配的准确性和效率。匹配成功返回对应的 LoadedModule 实例，否则返回 null。
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="httpmethod">请求的HTTP 方法</param>
    /// <returns></returns>
    public LoadedModule? MatchModule(string path, string httpmethod)
    {
        if (!_opts.EnableCache)
        {
            return Modules.FirstOrDefault(m => m.MatchPath(path, httpmethod));
        }

        string key = httpmethod + ":" + path;
        CacheEntry? entry;
        // 1. 读锁尝试获取缓存
        _rwLock.EnterUpgradeableReadLock();
        try
        {
            // 1. 先尝试获取缓存
            if (_matchCache.TryGetValue(key, out entry))
            {
                // 命中，升级为写锁更新 LRU
                _rwLock.EnterWriteLock();
                try
                {
                    _accessOrder.Remove(entry.Node);
                    _accessOrder.AddFirst(entry.Node);
                }
                finally
                {
                    _rwLock.ExitWriteLock();
                }
                entry.LastAccessTime = DateTime.Now;
                return entry.Module;
            }

            // 2. 未命中，计算结果
            LoadedModule module = null;
            _rwLock.EnterWriteLock();
            try
            {

                // 双重检查（可能其他线程已添加）
                if (_matchCache.TryGetValue(key, out entry))
                {
                    _accessOrder.Remove(entry.Node);
                    _accessOrder.AddFirst(entry.Node);
                    entry.LastAccessTime = DateTime.Now;
                    return entry.Module;
                }
                module = Modules.FirstOrDefault(m => m.MatchPath(path, httpmethod));
                var node = _accessOrder.AddFirst(key);
                // 3. 添加到缓存（原子操作）
                entry = new CacheEntry { Module = module, LastAccessTime = DateTime.Now, Node = node };
                _matchCache[key] = entry;
            }
            finally
            {
                _rwLock.ExitWriteLock();
            }

            if (_matchCache.Count > MaxCacheSize && !isdoingclear)
            {
                Task.Run(() => ClearExpiredCache());
            }
            return module;
        }
        finally
        {
            _rwLock.ExitUpgradeableReadLock();
        }

    }

    const int mincachesize = 10000;
    int MaxCacheSize
    {
        get
        {
            int size = _opts.MaxCacheSize;
            return size < mincachesize ? mincachesize : size;
        }
    }

    volatile bool isdoingclear = false;
    void ClearExpiredCache()
    {
        if (isdoingclear)
            return;
        isdoingclear = true;

        try
        {
            _rwLock.EnterWriteLock();
            try
            {
                LinkedListNode<string> node;
                int maxsize = (int)(MaxCacheSize * 0.8);
                // 超过限制，清理最久未使用的
                while (_matchCache.Count > maxsize && (node = _accessOrder.Last) != null)
                {
                    string lastKey = node.Value;
                    _matchCache.TryRemove(lastKey, out var entry);
                    _accessOrder.RemoveLast();
                }
            }
            finally
            {
                _rwLock.ExitWriteLock();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "ClearExpiredCache error");
        }
        finally
        {
            isdoingclear = false;
        }


    }

    /// <summary>
    /// 清除匹配缓存，在模块加载/卸载时调用
    /// </summary>
    void ClearMatchCache(LoadedModule mod)
    {

        try
        {
            _rwLock.EnterWriteLock();

            var keysToRemove = _matchCache
     .Where(kvp => kvp.Value.Module == mod)
     .Select(kvp => kvp.Key)
     .ToList();
            foreach (var key in keysToRemove)
            {
                if (_matchCache.TryRemove(key, out var entry))
                {
                    var node = entry.Node;
                    if (node != null)
                    {
                        _accessOrder.Remove(node);
                    }
                }
            }
        }
        finally
        {
            _rwLock.ExitWriteLock();
        }

    }

    internal void ClearMatchCache()
    {
        _matchCache.Clear();
        _accessOrder.Clear();
    }

    // 使用只锁保护 _modules 列表
    private readonly object _modulesLock = new object();
    private readonly List<LoadedModule> _modules = new();


    volatile bool modulechange = true;
    IReadOnlyList<LoadedModule> _readOnlyloadedModules;

    /// <summary>
    /// 当前已加载的模块列表，按照加载时间倒序排序，最新加载的模块排在前面，便于在请求匹配时优先匹配最新的模块，注意在访问这个属性时要考虑线程安全性和性能问题，使用锁保护 _modules 列表，并使用一个标志位 modulechange 来判断是否需要重新生成只读列表，以避免每次访问都进行排序和创建新列表的开销。
    /// </summary>
    public IReadOnlyList<LoadedModule> Modules
    {
        get
        {
            if (modulechange)
            {
                lock (_modulesLock)
                {
                    if (modulechange)
                    {
                        modulechange = false;
                        var list = _modules.ToList();
                        list.Sort((a, b) => -a.LoadDateTime.CompareTo(b.LoadDateTime));
                        _readOnlyloadedModules = list.AsReadOnly();
                    }
                }
            }
            return _readOnlyloadedModules;
        }
    }

    ConcurrentDictionary<string, DateTimeOffset> UnloadingALC { get; } = new ConcurrentDictionary<string, DateTimeOffset>();

    /// <summary>
    /// 卸载中的 AssemblyLoadContext 信息列表，供外部监控使用
    /// </summary>
    public string[] UnloadingALCInfo => UnloadingALC.Select(p => p.Value.ToString("o") + " " + p.Key).ToArray();

    /// <summary>
    /// 加载模块的方法，从指定的 DLL 文件路径加载程序集，并创建一个新的 AssemblyLoadContext 进行隔离，确保每个模块的依赖和版本不会相互干扰，加载成功后会将程序集添加到 MVC 的 ApplicationPartManager 中，以便 MVC 能够识别模块中的控制器和页面，同时会实例化模块中实现了 IHotModule 接口的类型，并将这些实例保存在 LoadedModule 的 ModuleInstances 列表中，以便在卸载时调用 Dispose 方法进行资源清理。加载过程中会验证版本前缀的唯一性和 DLL 文件的存在性，确保模块的正确加载和管理。加载成功后会返回一个 LoadedModule 实例，包含模块的相关信息和资源，供后续使用和管理。
    /// </summary>
    /// <param name="path"></param>
    /// <param name="versionPrefix"></param>
    /// <param name="savemodelinfo"></param>
    /// <param name="loaddate"></param>
    /// <returns></returns>
    /// <exception cref="Exception"></exception>
    public LoadedModule? LoadModule(string path, string versionPrefix, bool savemodelinfo = true, DateTimeOffset? loaddate = null)
    {
        path = Path.GetFullPath(path);
        versionPrefix = versionPrefix?.Trim().TrimStart('/').TrimEnd('/') ?? "";
        loaddate = loaddate ?? DateTimeOffset.Now;
        if (string.IsNullOrEmpty(versionPrefix)) throw new Exception("版本号必须输入");
        if (!File.Exists(path)) throw new Exception("dll文件不存在:" + path);
        var exist = Modules.FirstOrDefault(m => m.FilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (exist != null) throw new Exception("dll文件:" + path + "已经加载，对应版本号:" + exist.VersionPrefix + ",不能重复加载！");

        var alc = new AssemblyLoadContext("hot-" + Guid.NewGuid(), isCollectible: true);
        try
        {

            var asm = alc.LoadFromAssemblyPath(path);
            // Add assembly as ApplicationPart so MVC will discover controllers/pages on next rebuild
            var part = new AssemblyPart(asm);
            _partManager.ApplicationParts.Add(part);
            var part2 = new CompiledRazorAssemblyPart(asm);
            _partManager.ApplicationParts.Add(part2);

            var mod = new LoadedModule { VersionPrefix = versionPrefix, LoadContext = alc, Assembly = asm, Part = part, FilePath = path, Part2 = part2, LoadDateTime = loaddate.Value };

            lock (_modulesLock)
            {
                string alcInfo = mod.ALCInfo;
                alc.Unloading += ctx =>
                {
                    UnloadingALC.TryRemove(alcInfo, out _);
                    _logger.LogInformation("ALC Unloaded Ok: {0}", alcInfo);
                };
                _modules.Add(mod);
                modulechange = true;

                if (savemodelinfo)
                {
                    SaveModelInfo();
                }
            }



            // Discover IHotModule implementations and invoke Configure
            try
            {
                var hotModuleType = typeof(IHotModule);
                var types = asm.GetExportedTypes().Where(t => hotModuleType.IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract).ToList();
                foreach (var t in types)
                {
                    object? instance = null;
                    try
                    {
                        // Try to create with DI if possible
                        instance = ActivatorUtilities.CreateInstance(_serviceProvider, t);
                    }
                    catch
                    {
                        try { instance = Activator.CreateInstance(t); } catch { instance = null; }
                    }

                    if (instance is IHotModule hm)
                    {
                        mod.ModuleInstances.Add(hm);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Module activation error {0} {1}", versionPrefix, path);
            }

            _logger.LogInformation("Loaded hot module {0} from {1}", versionPrefix, path);
            return mod;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Load module failed {0}", path);
            try { alc.Unload(); } catch { }
            throw new Exception("加载模块失败:" + ex.Message, ex);
        }
    }
    /// <summary>
    /// 卸载模块的方法，接受一个 LoadedModule 实例作为参数，首先将模块的 ALC 信息添加到 UnloadingALC 字典中，以便外部监控正在卸载的 ALC，然后从 _modules 列表中移除该模块，并调用 ClearMatchers 方法清除模块的路由模板匹配器和匹配缓存，最后调用 SaveModelInfo 方法保存当前的模块信息。接下来尝试等待正在处理请求的数量降为 0，最多等待一定时间（默认为 30 秒），以实现优雅卸载，避免强制卸载导致请求失败或数据丢失。最后从 ApplicationPartManager 中移除模块的 ApplicationPart 和 CompiledRazorAssemblyPart，并调用 Dispose 方法清理模块实例的资源，最后调用 AssemblyLoadContext.Unload 方法请求卸载模块的 ALC，并记录卸载请求的日志信息。如果在卸载过程中发生异常，则记录错误日志。
    /// </summary>
    /// <param name="mod"></param>
    public void UnloadModule(LoadedModule mod, bool savemodelinfo = true)
    {
        if (mod == null) return;



        lock (_modulesLock)
        {
            UnloadingALC.TryAdd(mod.ALCInfo, DateTimeOffset.Now);
            _modules.Remove(mod);
            mod.ClearMatchers();
            modulechange = true;
            if (savemodelinfo)
            {
                SaveModelInfo();
            }
            // 清除缓存
            ClearMatchCache(mod);

        }

        try
        {
            // Wait for active requests to drain
            var wait = _opts?.DrainWaitSeconds ?? 30;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (mod.ActiveRequests > 0 && sw.Elapsed.TotalSeconds < wait)
            {
                _logger.LogInformation("Waiting for {0} active requests to drain for module {1}", mod.ActiveRequests, mod.VersionPrefix);
                System.Threading.Thread.Sleep(200);
            }

            if (mod.Part != null)
            {
                _partManager.ApplicationParts.Remove(mod.Part);
            }
            if (mod.Part2 != null)
            {
                _partManager.ApplicationParts.Remove(mod.Part2);
            }

            // Dispose module instances
            foreach (var mi in mod.ModuleInstances)
            {
                try { mi.Dispose(); } catch { }
            }

            mod.LoadContext.Unload();
            _logger.LogInformation("Requested unload {0} {1}", mod.VersionPrefix, mod.FilePath);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unload failed {0} {1}", mod.VersionPrefix, mod.FilePath);
        }


    }

    /// <summary>
    /// 模块信息类，用于保存模块的版本前缀、文件路径和加载时间等信息，供保存和加载模块信息时使用，注意这个类应该是简单的数据结构，不包含任何逻辑，以便于序列化和反序列化，确保在保存和加载模块信息时能够正确地映射到 LoadedModule 的相关属性。这个类的实例会被序列化为 JSON 格式保存在指定的文件中，以便在应用重启后能够恢复之前加载的模块状态。
    /// </summary>
    class ModelInfo
    {
        public string VersionPrefix { get; set; }
        public string FilePath { get; set; }

        public DateTimeOffset LoadDateTime { get; set; }
    }

    /// <summary>
    /// 保存当前已加载模块的信息到指定的文件中，供应用重启后恢复模块状态使用，保存的信息包括模块的版本前缀、文件路径和加载时间等，注意在保存时要考虑线程安全性和性能问题，使用 try-catch 块捕获可能发生的异常，并记录错误日志，以确保在保存模块信息失败时能够及时发现和处理问题。保存成功后会将模块信息序列化为 JSON 格式，并写入到指定的文件中，以便在应用重启后能够正确地加载之前的模块。
    /// </summary>
    public void SaveModelInfo()
    {
        try
        {
            var info = Modules.Select(mod => new ModelInfo { VersionPrefix = mod.VersionPrefix, FilePath = mod.FilePath, LoadDateTime = mod.LoadDateTime });
            var json = System.Text.Json.JsonSerializer.Serialize(info);
            var path = _opts.ModelInfoPath;
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save model info ");
        }
    }

    /// <summary>
    /// 从指定的文件中加载模块信息，并根据这些信息加载对应的模块，供应用重启后恢复之前的模块状态使用，加载的信息包括模块的版本前缀、文件路径和加载时间等，注意在加载时要考虑文件的存在性和格式正确性，使用 try-catch 块捕获可能发生的异常，并记录错误日志，以确保在加载模块信息失败时能够及时发现和处理问题。加载成功后会将文件中的 JSON 格式的模块信息反序列化为 ModelInfo 对象列表，并根据这些信息调用 LoadModule 方法加载对应的模块，以便在应用重启后能够正确地恢复之前的模块状态。
    /// </summary>
    void LoadModelInfo()
    {
        try
        {
            var path = _opts.ModelInfoPath;
            if (!File.Exists(path)) return;
            var json = File.ReadAllText(path);
            var info = System.Text.Json.JsonSerializer.Deserialize<List<ModelInfo>>(json);
            if (info == null) return;
            foreach (var item in info)
            {
                try
                {
                    LoadModule(item.FilePath, item.VersionPrefix, false, item.LoadDateTime);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to load module from model info for {0} {1}", item.VersionPrefix, item.FilePath);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load model info");
        }
    }
}

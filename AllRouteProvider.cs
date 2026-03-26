using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing.Template;

namespace HotreloadWebApplication
{
    /// <summary>
    /// 当前所有路由提供者，负责从IActionDescriptorCollectionProvider获取当前所有的路由，并更新VersionedAssemblyManager中每个模块的TemplateMatchers列表
    /// </summary>
    public class AllRouteProvider
    {

        private readonly IActionDescriptorCollectionProvider _actioncollectionProvider;
        private readonly VersionedAssemblyManager _versionedAssemblyManager;
        private readonly HotReloadChangeProvider _hotReloadChangeProvider;
        private readonly HotReloadOptions _hotReloadOptions;
        private readonly List<string> _cachedRoutes = new List<string>();
        int changenum = -1;


        public AllRouteProvider(IActionDescriptorCollectionProvider actionDescriptorCollectionProvider,
           VersionedAssemblyManager versionedAssemblyManager, HotReloadChangeProvider hotReloadChange,
           HotReloadOptions opts
           )
        {
            _actioncollectionProvider = actionDescriptorCollectionProvider;
            _versionedAssemblyManager = versionedAssemblyManager;
            _hotReloadChangeProvider = hotReloadChange;
            _hotReloadOptions = opts;
        }


        int RouteWaitTimeout
        {
            get
            {
                int timeout = _hotReloadOptions.WaitRouteTimeout;
                timeout = timeout < 0 ? 0 : timeout;
                return timeout;
            }
        }

        void SetEnableCache()
        {
            if (!_hotReloadOptions.AutoEnableCache)
            {
                return;
            }
            int size = _cachedRoutes.Count;
            int autoenablesize = _hotReloadOptions.AutoEnableCacheRouteSize;
            _hotReloadOptions.EnableCache = size > autoenablesize;
        }
        /// <summary>
        /// 获取当前所有的路由，并更新VersionedAssemblyManager中每个模块的TemplateMatchers列表
        /// </summary>
        public bool UpdateRoutes()
        {
            // 使用双重检查锁定，避免不必要的锁竞争
            if (changenum == _hotReloadChangeProvider.ChangeNumber) return true;

            // 尝试获取锁，如果获取不到立即返回（避免阻塞）
            bool lockTaken = false;
            try
            {

                Monitor.TryEnter(_cachedRoutes, TimeSpan.FromMilliseconds(RouteWaitTimeout), ref lockTaken);
                if (!lockTaken) return false; // 有其他线程在更新，跳过本次更新

                // 双重检查
                if (changenum == _hotReloadChangeProvider.ChangeNumber) return true;

                _cachedRoutes.Clear();
                _versionedAssemblyManager.ClearMatchCache();
                var mods = _versionedAssemblyManager.Modules;
                var pathParts = new List<string>();

                var actionDescriptors = _actioncollectionProvider.ActionDescriptors.Items;

                foreach (var m in mods)
                {
                    m.ClearMatchers();
                }

                foreach (var descriptor in actionDescriptors)
                {
                    string routetemplate = "";
                    if (descriptor.AttributeRouteInfo?.Template != null)
                    {
                        routetemplate = "/" + descriptor.AttributeRouteInfo.Template;
                    }
                    else
                    {
                        descriptor.RouteValues.TryGetValue("Controller", out var controller);
                        descriptor.RouteValues.TryGetValue("Action", out var action);
                        descriptor.RouteValues.TryGetValue("Area", out var area);


                        pathParts.Clear();
                        if (!string.IsNullOrEmpty(area)) pathParts.Add(area);
                        if (!string.IsNullOrEmpty(controller)) pathParts.Add(controller);
                        if (!string.IsNullOrEmpty(action)) pathParts.Add(action);
                        routetemplate = "/" + string.Join("/", pathParts);
                    }
                    _cachedRoutes.Add(routetemplate);
                    VersionedAssemblyManager.LoadedModule mod = null;

                    List<string> httpmothds = new List<string>();

                    foreach (var c in descriptor.ActionConstraints ?? Array.Empty<IActionConstraintMetadata>())
                    {
                        if (c is HttpMethodActionConstraint httpmethodconstraint)
                        {
                            httpmothds.AddRange(httpmethodconstraint.HttpMethods);
                        }
                    }


                    if (descriptor is ControllerActionDescriptor descriptor1)
                    {
                        mod = mods.FirstOrDefault(m => m.Assembly == descriptor1.ControllerTypeInfo.Assembly);
                    }
                    else if (descriptor is CompiledPageActionDescriptor descriptor2)
                    {
                        mod = mods.FirstOrDefault(m => m.Assembly == descriptor2.PageTypeInfo.Assembly);
                    }
                    if (mod != null)
                    {
                        var template = TemplateParser.Parse(routetemplate);
                        mod.TemplateMatchers.Add(new VersionedAssemblyManager.LoadedModuleTemplateMatcher() { HttpMethod = httpmothds.ToArray(), Matcher = new TemplateMatcher(template, GetDefaults(template)) });
                    }
                }

                foreach (var m in mods)
                {
                    m.TemplateMatchers.Sort((a, b) => -string.Compare(a.Matcher.Template.TemplateText, b.Matcher.Template.TemplateText, StringComparison.OrdinalIgnoreCase));
                }
                SetEnableCache();
                changenum = _hotReloadChangeProvider.ChangeNumber;

            }
            finally
            {
                if (lockTaken) Monitor.Exit(_cachedRoutes);
            }

            return true;
        }

        private static RouteValueDictionary GetDefaults(RouteTemplate parsedTemplate)
        {
            var result = new RouteValueDictionary();
            foreach (var parameter in parsedTemplate.Parameters)
            {
                if (parameter.DefaultValue != null)
                {
                    result.Add(parameter.Name, parameter.DefaultValue);
                }
            }
            return result;
        }

        /// <summary>
        /// 获取当前所有的路由
        /// </summary>
        /// <returns></returns>
        public List<string> GetAllRoutes()
        {
            UpdateRoutes();
            return _cachedRoutes;
        }

    }
}

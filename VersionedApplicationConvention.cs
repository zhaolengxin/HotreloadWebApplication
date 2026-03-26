using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.Extensions.Options;

namespace HotreloadWebApplication;

/// <summary>
/// 应用程序级别约定，为版本化模块添加控制器和动作路由前缀
/// 支持特性路由和约定路由两种方式
/// </summary>
internal class VersionedApplicationConvention : IApplicationModelConvention
{
    private readonly VersionedAssemblyManager _manager;

    private readonly ILogger<VersionedApplicationConvention> _logger;

    public VersionedApplicationConvention(
        VersionedAssemblyManager manager,
        ILogger<VersionedApplicationConvention> logger)
    {
        _manager = manager;
        _logger = logger;
    }

    public void Apply(ApplicationModel application)
    {

        // 获取动态加载的模块
        var modules = _manager.Modules;
        var controllers = application.Controllers;

        foreach (var ctrl in controllers)
        {
            var mod = modules.FirstOrDefault(m => m.Assembly == ctrl.ControllerType.Assembly);
            if (mod == null)
                continue;
            var prefix = mod.VersionPrefix;

            foreach (var sel in ctrl.Selectors)
            {
                if (sel.AttributeRouteModel is null)
                {
                    // 没有特性路由，创建默认的带版本前缀的路由
                    sel.AttributeRouteModel = new Microsoft.AspNetCore.Mvc.ApplicationModels.AttributeRouteModel
                    {
                        Template = $"{prefix}/[controller]/[action]"
                    };
                }
                else
                {
                    // 已有特性路由，添加版本前缀
                    var originalTemplate = sel.AttributeRouteModel.Template;
                    sel.AttributeRouteModel.Template = $"{prefix}/{originalTemplate}";
                }
            }
            //处理动作级别的绝对特性路由
            foreach (var act in ctrl.Actions)
            {
                foreach (var sel in act.Selectors)
                {
                    if (sel.AttributeRouteModel != null && sel.AttributeRouteModel.IsAbsoluteTemplate)
                    {
                        var originalTemplate = sel.AttributeRouteModel.Template;
                        sel.AttributeRouteModel.Template = $"{prefix}/{originalTemplate}";
                    }
                }
            }
        }

    }




}

/// <summary>
/// 配置 MVC Options 以添加 VersionedApplicationConvention
/// </summary>
internal class VersionedApplicationConventionSetup : IConfigureOptions<MvcOptions>
{
    private readonly VersionedApplicationConvention _convention;
    private readonly HotReloadControllerConvention _controllerConvention;

    public VersionedApplicationConventionSetup(VersionedApplicationConvention convention, HotReloadControllerConvention controllerConvention)
    {
        _convention = convention;
        _controllerConvention = controllerConvention;
    }

    public void Configure(MvcOptions options)
    {
        options.Conventions.Add(_convention);
        options.Conventions.Add(_controllerConvention);
    }
}
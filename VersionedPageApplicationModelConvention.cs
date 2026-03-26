using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace HotreloadWebApplication;

/// <summary>
/// Razor Pages 级别约定，为版本化模块添加页面路由前缀
/// </summary>
// Adds prefixed selectors for Razor Pages coming from loaded modules
internal class VersionedPageApplicationModelConvention : IPageApplicationModelConvention
{
    private readonly VersionedAssemblyManager _manager;
    private readonly ILogger<VersionedPageApplicationModelConvention> _logger;

    public VersionedPageApplicationModelConvention(VersionedAssemblyManager manager, ILogger<VersionedPageApplicationModelConvention> logger)
    {
        _manager = manager;
        _logger = logger;
    }

    public void Apply(PageApplicationModel model)
    {
        var mod = _manager.Modules.FirstOrDefault(m => m.Assembly == model.PageType.Assembly);
        if (mod == null)
            return;
        var dec = model.ActionDescriptor;
        var prefix = mod.VersionPrefix;
        dec.AttributeRouteInfo?.Template = prefix + "/" + dec.AttributeRouteInfo.Template;

    }
}
/// <summary>
/// 配置 Razor Pages Options 以添加 VersionedPageApplicationModelConvention
/// </summary>
internal class VersionedPageApplicationModelConventionSetup : IConfigureOptions<RazorPagesOptions>
{
    private readonly VersionedPageApplicationModelConvention _convention;

    public VersionedPageApplicationModelConventionSetup(VersionedPageApplicationModelConvention convention)
    {
        _convention = convention;
    }

    public void Configure(RazorPagesOptions options)
    {
        options.Conventions.Add(_convention);
    }
}
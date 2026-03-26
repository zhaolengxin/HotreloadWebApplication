using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HotreloadWebApplication
{
    /// <summary>
    /// 热重载 Controller 约定，动态配置路由和授权
    /// </summary>
    internal class HotReloadControllerConvention : IControllerModelConvention
    {
        private readonly HotReloadOptions _opts;

        public HotReloadControllerConvention(HotReloadOptions opts)
        {
            _opts = opts;
        }

        public void Apply(ControllerModel controller)
        {
            if (controller.ControllerType != typeof(HotReloadController))
                return;

            // 配置路由前缀
            var routePrefix = _opts.RoutePrefix.Trim('/');
            foreach (var selector in controller.Selectors)
            {
                if (selector.AttributeRouteModel == null)
                {
                    selector.AttributeRouteModel = new AttributeRouteModel { Template = routePrefix };
                }
                else
                {
                    selector.AttributeRouteModel.Template = routePrefix + "/" + selector.AttributeRouteModel.Template;
                }
            }

            // 配置授权
            if (!string.IsNullOrEmpty(_opts.AuthorizationPolicy))
            {
                controller.Filters.Add(new HotReloadAuthorizeFilter(_opts));
            }
        }
    }

    /// <summary>
    /// 授权过滤器，用于应用 HotReloadAuthorizeAttribute
    /// </summary>
    internal class HotReloadAuthorizeFilter : IAsyncAuthorizationFilter
    {
        private readonly HotReloadOptions _authorizeData;

        public HotReloadAuthorizeFilter(HotReloadOptions authorizeData)
        {
            _authorizeData = authorizeData;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {

            // 检查用户是否已认证
            if (context.HttpContext.User == null || !context.HttpContext.User.Identity.IsAuthenticated)
            { 
                context.Result = new UnauthorizedResult();  // 返回 401 未授权
                return;
            }

            var authorizationService = context.HttpContext.RequestServices.GetRequiredService<IAuthorizationService>();
            var result =await authorizationService.AuthorizeAsync(context.HttpContext.User, _authorizeData.AuthorizationPolicy);

            if (!result.Succeeded)
            {
                context.Result = new ChallengeResult();                 
            }

        }
    }
}

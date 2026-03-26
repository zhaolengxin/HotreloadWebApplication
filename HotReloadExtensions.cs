using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace HotreloadWebApplication
{
    public static class HotReloadExtensions
    {
        /// <summary>
        /// 添加热重载服务，必须在AddControllers、 AddControllersWithViews 、 AddRazorPages 之后添加
        /// </summary>
        /// <param name="services"></param>
        /// <param name="configure"></param>
        /// <param name="configure2"></param>
        public static void AddHotReload(this IServiceCollection services, Action<HotReloadOptions>? configoptions = null)
        {
            services.AddSingleton<HotReloadChangeProvider>();
            //必须这样加服务，不得改动
            services.AddSingleton<IActionDescriptorChangeProvider>(sp => sp.GetRequiredService<HotReloadChangeProvider>());

            services.AddSingleton<VersionedAssemblyManager>();
            services.AddSingleton<HotReloadService>();
            var hrOpts = new HotReloadOptions();
            configoptions?.Invoke(hrOpts);
            services.AddSingleton(hrOpts);
            services.AddSingleton<HotReloadSecurityService>();

            services.AddSingleton<AllRouteProvider>();

            // 注册 Convention 服务
            services.AddSingleton<VersionedApplicationConvention>();
            services.AddSingleton<VersionedPageApplicationModelConvention>();
            services.AddSingleton<HotReloadControllerConvention>();


            //一定要放到最后，确保在 MVC 和 Razor Pages 配置完成后添加 Convention 配置，否则RazorPage不生效
            services.AddSingleton<IConfigureOptions<Microsoft.AspNetCore.Mvc.MvcOptions>, VersionedApplicationConventionSetup>();
            services.AddSingleton<IConfigureOptions<Microsoft.AspNetCore.Mvc.RazorPages.RazorPagesOptions>, VersionedPageApplicationModelConventionSetup>();

        }


        /// <summary>
        /// 使用热重载中间件，必须放在 UseRouting 之前，这样它才能在路由匹配之前修改请求路径
        /// </summary>
        /// <param name="app"></param>
        /// <returns></returns>
        public static IApplicationBuilder UseHotReload(this IApplicationBuilder app)
        {

            if (app is WebApplication web)
            {
                web.Configuration.GetSection("HotReload").Bind(app.ApplicationServices.GetRequiredService<HotReloadOptions>());
            }
            if (!app.Properties.ContainsKey(nameof(VersionPrefixMiddleware)))
            {
                // 添加中间件以处理版本前缀,必须放到 UseRouting 之前，这样它才能在路由匹配之前修改请求路径
                app.UseMiddleware<VersionPrefixMiddleware>();

                app.Properties[nameof(VersionPrefixMiddleware)] = typeof(VersionPrefixMiddleware);
            }

            return app;
        }
    }
}

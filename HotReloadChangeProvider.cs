using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Primitives;

namespace HotreloadWebApplication;
/// <summary>
/// IActionDescriptorCollectionProvider当前路由已变更的提供者，每次调用NotifyChange时都会触发GetChangeToken返回的令牌取消，从而通知ASP.NET Core重新构建路由表
/// </summary>
public class HotReloadChangeProvider : IActionDescriptorChangeProvider
{
    private CancellationTokenSource _cts = new CancellationTokenSource();

    public IChangeToken GetChangeToken() => new CancellationChangeToken(_cts.Token);

    int changenum = 0;
    /// <summary>
    /// 通知ASP.NET Core重新构建路由表
    /// </summary>
    public void NotifyChange()
    {
        var prev = Interlocked.Exchange(ref _cts, new CancellationTokenSource());
        try
        {
            prev.Cancel();
            changenum += 1;
        }
        catch { }
    }
    /// <summary>
    /// 获取当前的变更次数，每次调用NotifyChange时都会增加1
    /// </summary>
    public int ChangeNumber => changenum;
}

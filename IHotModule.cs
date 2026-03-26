namespace HotreloadWebApplication;

/// <summary>
/// 热模块接口，表示一个动态加载的模块，实现IDisposable以便在卸载时释放资源
/// </summary>
public interface IHotModule : IDisposable
{

}

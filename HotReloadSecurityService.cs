using System.Security.Cryptography;
using System.Text;

namespace HotreloadWebApplication;

/// <summary>
/// 热重载签名验证服务，默认使用HMACSHA256算法，验证请求的path和timestamp是否被篡改，以及timestamp是否过期（默认允许10秒的时钟偏移）
/// </summary>
public class HotReloadSecurityService
{
    private readonly HotReloadOptions _opts;

    public HotReloadSecurityService(HotReloadOptions opts) => _opts = opts;

    /// <summary>
    /// 签名验证，返回true表示验证通过，false表示验证失败（包括未启用验证、缺少密钥、timestamp无效、签名不匹配等情况）
    /// </summary>
    /// <param name="path"></param>
    /// <param name="timestamp"></param>
    /// <param name="signature"></param>
    /// <returns></returns>
    public bool ValidateSignature(string path, string timestamp, string signature)
    {
        if (!_opts.EnableValidateSignature) return true;
        if (string.IsNullOrEmpty(_opts.Secret)) return false;
        if (!long.TryParse(timestamp, out var ts)) return false;

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - ts) > _opts.MaxSkewSeconds) return false;

        var payload = path + "|" + timestamp;
        using var h = new HMACSHA256(Encoding.UTF8.GetBytes(_opts.Secret));
        var sig = Convert.ToHexString(h.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        return sig == signature?.ToLowerInvariant();
    }
}

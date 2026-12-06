using System.Reflection;

namespace Zhibei.Desktop;

static class AppDistribution
{
    static readonly string[] VersionParts = typeof(AppDistribution).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+', 2);

    public static string Version => VersionParts[0];

#if ZHIBEI_STORE_BUILD
    public static bool StoreManaged => true;
#else
    public static bool StoreManaged => false;
#endif

    public static string AboutVersion => $"版本 {Version} · {ChannelLabel}";

    static string ChannelLabel
    {
        get
        {
#if DEBUG || ZHIBEI_TEST_BUILD
            return VersionParts.Length == 2 ? $"测试版（构建 {VersionParts[1]}）" : "测试版";
#else
            return StoreManaged ? "商店版" : "下载版";
#endif
        }
    }

    public static Uri StorePage { get; } = new("ms-windows-store://pdp/?productid=9NMSR1VHPCMW");
}

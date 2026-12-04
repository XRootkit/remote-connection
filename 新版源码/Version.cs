using System.Reflection;
[assembly: AssemblyTitle("远程连接")]
[assembly: AssemblyProduct("远程连接")]
[assembly: AssemblyVersion(RemoteDesktopList.Release.Version)]
[assembly: AssemblyFileVersion(RemoteDesktopList.Release.Version)]
[assembly: AssemblyInformationalVersion(RemoteDesktopList.Release.Display)]
namespace RemoteDesktopList {
    internal static class Release {
        internal const string Version="1.0.10";
        internal const string Display="v"+Version;
    }
}

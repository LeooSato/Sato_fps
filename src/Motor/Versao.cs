using System.Reflection;
using System.Runtime.Versioning;

// Sem este atributo o .NET roda o app no modo de compatibilidade do 4.0
// (sem escala por monitor e com comportamentos antigos do WPF)
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle("Sato_fps")]
[assembly: AssemblyProduct("Sato_fps")]
[assembly: AssemblyDescription("Ajustes de desempenho do Windows para jogos")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0")]

namespace Sato_fps
{
    public static class Versao
    {
        public const string Texto = "1.0";
    }
}

using System.Reflection;
using System.Runtime.Versioning;
using Sato_fps;

// Sem este atributo o .NET roda o app no modo de compatibilidade do 4.0
// (sem escala por monitor e com comportamentos antigos do WPF)
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
// o app roda como administrador: DLL do driver so da pasta do Windows, nunca de ao lado do .exe
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]
[assembly: AssemblyTitle("Sato_fps")]
[assembly: AssemblyProduct("Sato_fps")]
[assembly: AssemblyDescription("Ajustes de desempenho do Windows para jogos")]
[assembly: AssemblyVersion(Versao.Texto + ".0.0")]
[assembly: AssemblyFileVersion(Versao.Texto + ".0.0")]
[assembly: AssemblyInformationalVersion(Versao.Texto)]

namespace Sato_fps
{
    public static class Versao
    {
        public const string Texto = "2.0";

        // "dono/repositorio" no GitHub, de onde vem a atualizacao. Vazio = app sem atualizacao.
        public const string Repositorio = "LeooSato/Sato_fps";

        // Parte publica da chave que assina as atualizacoes (a privada nunca fica no repositorio: veja chave.ps1)
        public const string ChavePublica = "<RSAKeyValue><Modulus>1Ai2ptvUYDo7mSbHYLM2JCpHiRuNNZ9qF6jAsfLtJuYdPgJmYq+BF9vz4I8oceUyKMd/worFTEKPS+6hEr+INW6IJTCtu3dhx11TJDJzYbwMdB+EFv0ULvV0dCE30GKV7ncRZx0ozCMOkCstb3apQRPOpEc4sSbmIM7+G5WWNtjNeI00sxDWVnkxj1NgQ23LlHJLHOwJABWejNSngmlm6g/H9Joc/hlAjPHN5hKJ9ePOoyv/LY8gyadBA1fXuk6wqbmSzwY3YIHU6JSjxa0v4RLOmYNgxgG2cWtVW+6bWRv8irir38epSVFOtZ8wNdjnY5nlGDZQ8TwRAh0hMIX0ikFVFzbAowKvq/wbd81E5F0Tkq8MfyPjVDbGPygNf6m5rjemVgxROQgf1A3rDIWLAD/JuuoAeUQUZmH5mhvientNOWaZPI2q2TmWPwxgcnAaHaUYstMHUEI3zkFh1wu8Jpgxu5gHgzvF9rrrv236nBQWiDzzJ36m8eDU3xLuIget</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    }
}

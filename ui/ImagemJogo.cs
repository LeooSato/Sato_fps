using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sato_fps.Ui
{
    // Icone de um .exe ou .ico, no tamanho pedido (o Windows escolhe a imagem mais proxima dentro do arquivo)
    public static class ImagemJogo
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int PrivateExtractIconsW(string arquivo, int indice, int largura, int altura, IntPtr[] icones, int[] ids, int quantos, int opcoes);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        static readonly Dictionary<string, ImageSource> guardados = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // Pode ser chamado fora da thread da tela: a imagem sai congelada
        public static ImageSource Le(string arquivo)
        {
            if (string.IsNullOrEmpty(arquivo)) return null;
            lock (guardados)
            {
                ImageSource s;
                if (guardados.TryGetValue(arquivo, out s)) return s;
                var h = new IntPtr[1];
                try
                {
                    if (PrivateExtractIconsW(arquivo, 0, 96, 96, h, new int[1], 1, 0) > 0 && h[0] != IntPtr.Zero)
                    {
                        s = Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        s.Freeze();
                    }
                }
                catch { s = null; }
                finally { if (h[0] != IntPtr.Zero) DestroyIcon(h[0]); }
                guardados[arquivo] = s;
                return s;
            }
        }

        // Quadro com o icone do jogo, ou o desenho padrao se ele nao tem
        public static FrameworkElement Quadro(string arquivo, double tamanho)
        {
            ImageSource s = Le(arquivo);
            if (s == null) return U.BlocoIcone(Icones.Jogo, "neutro", tamanho);
            var im = new Image();
            im.Source = s; im.Width = tamanho; im.Height = tamanho;
            im.VerticalAlignment = VerticalAlignment.Top;
            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
            return im;
        }
    }
}

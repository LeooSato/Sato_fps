using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Sato_fps
{
    // Um ajuste do perfil importado, comparado com este PC
    public class ItemPerfil
    {
        public Ajuste Ajuste;
        public Situacao Situacao;
        public bool Marcado;            // vem marcado para aplicar
    }

    public class PlanoPerfil
    {
        public List<ItemPerfil> Mudam = new List<ItemPerfil>(), JaAssim = new List<ItemPerfil>(), NaoServem = new List<ItemPerfil>();
        public int Desconhecidos;
    }

    // Lista de ajustes para mandar a um amigo. O arquivo vem de fora e o app roda como administrador:
    // dele so saem ids, e so valem os que existem no catalogo. O que cada um muda esta sempre no app.
    public class Perfil
    {
        public const int VersaoAtual = 1;
        public const int Maximo = 64 * 1024;        // bytes; um perfil com todos os ajustes tem menos de 2 KB
        const int MaximoItens = 300;

        public string Erro;                         // por que o arquivo foi recusado; null = da para usar
        public List<string> Ids = new List<string>();
        public int Ignorados;                       // itens que nem parecem um id

        static Perfil Recusa(string motivo) { var p = new Perfil(); p.Erro = motivo; return p; }

        // Ajustes ligados neste PC, aplicados pelo app ou nao
        public static List<string> Ativos()
        {
            return Catalogo.Todos().Where(a => { Estado e = a.Le().Estado; return e == Estado.Ativo || e == Estado.JaEstava; }).Select(a => a.Id).ToList();
        }

        public static string Texto(IEnumerable<string> ids)
        {
            return "{\r\n  \"app\": \"Sato_fps\",\r\n  \"tipo\": \"perfil\",\r\n  \"versao\": " + VersaoAtual + ",\r\n  \"ajustes\": [\r\n" +
                   string.Join(",\r\n", ids.Select(i => "    \"" + i + "\"")) + "\r\n  ]\r\n}\r\n";
        }

        public static Perfil Abre(string arquivo)
        {
            var dados = new byte[Maximo + 1];
            int n = 0;
            try
            {
                // le no maximo o limite, sem confiar no tamanho que o disco informa
                using (var f = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    for (int lidos; n < dados.Length && (lidos = f.Read(dados, n, dados.Length - n)) > 0; ) n += lidos;
            }
            catch (Exception e) { return Recusa("não deu para abrir o arquivo (" + Sistema.Explica(e) + ")"); }
            if (n > Maximo) return Recusa("o arquivo é grande demais para ser um perfil do Sato_fps");
            using (var sr = new StreamReader(new MemoryStream(dados, 0, n), Encoding.UTF8)) return Le(sr.ReadToEnd());
        }

        public static Perfil Le(string json)
        {
            Dictionary<string, object> d;
            try
            {
                var j = new JavaScriptSerializer();
                j.MaxJsonLength = Maximo; j.RecursionLimit = 5;
                d = j.DeserializeObject(json) as Dictionary<string, object>;
            }
            catch (Exception) { return Recusa("o arquivo está estragado"); }
            object app, tipo, versao, ajustes;
            if (d == null || !d.TryGetValue("app", out app) || !d.TryGetValue("tipo", out tipo) || !"Sato_fps".Equals(app) || !"perfil".Equals(tipo))
                return Recusa("este arquivo não é um perfil do Sato_fps");
            if (!d.TryGetValue("versao", out versao) || !(versao is int) || (int)versao < 1) return Recusa("o arquivo está estragado");
            if ((int)versao > VersaoAtual) return Recusa("este perfil foi feito por uma versão mais nova do Sato_fps. Atualize o app e tente de novo");
            var lista = d.TryGetValue("ajustes", out ajustes) ? ajustes as object[] : null;
            if (lista == null || lista.Length > MaximoItens) return Recusa("o arquivo está estragado");

            var p = new Perfil();
            foreach (object o in lista)
            {
                string id = o as string;
                if (id == null || !Regex.IsMatch(id, @"\A[a-z0-9-]{1,40}\z")) { p.Ignorados++; continue; }
                if (!p.Ids.Contains(id)) p.Ids.Add(id);
            }
            return p;
        }

        // O que o perfil mudaria neste PC. So le: quem aplica e a pessoa, depois de conferir.
        public PlanoPerfil Compara()
        {
            var plano = new PlanoPerfil();
            var conhecidos = Catalogo.Todos().Where(a => Ids.Contains(a.Id)).ToList();
            plano.Desconhecidos = Ignorados + Ids.Count - conhecidos.Count;
            foreach (Ajuste a in conhecidos)
            {
                var i = new ItemPerfil();
                i.Ajuste = a; i.Situacao = a.Le();
                i.Marcado = a.Confirmar == null && a.Prova != "Pode piorar";
                (i.Situacao.Estado == Estado.Disponivel ? plano.Mudam : i.Situacao.Estado == Estado.NaoSeAplica ? plano.NaoServem : plano.JaAssim).Add(i);
            }
            return plano;
        }
    }
}

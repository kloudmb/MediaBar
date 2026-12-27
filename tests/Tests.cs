using System;
using MediaBar;
static class Tests
{
    static int fails;
    static void Eq(object want, object got, string name)
    {
        bool ok = Equals(want, got); if (!ok) fails++;
        Console.WriteLine((ok ? "ok    " : "FALHA ") + name + (ok ? "" : ": esperado " + want + ", veio " + got));
    }
    static int Main()
    {
        var s = new Settings { Side = "right", Offset = 33, ShowCover = false, Accent = "#FF00AA", Theme = "dark" };
        var r = Settings.Parse(s.Serialize());
        Eq(string.Join("|", s.Serialize()), string.Join("|", r.Serialize()), "salvar e reler preserva tudo");
        var bad = Settings.Parse(new[] { "Side=cima", "VolumeStep=999", "Accent=#zzz", "TextWidth=abc", "lixo", "Nada=1" });
        Eq("left", bad.Side, "lado invalido"); Eq(20, bad.VolumeStep, "passo limitado");
        Eq("#1ED760", bad.Accent, "cor invalida"); Eq(130, bad.TextWidth, "numero invalido");
        var a = Placement.Find("left", 0, 739, 1004, 1642, 8, 10);
        Eq(18, a.Start, "esquerda inicio"); Eq(731, a.End, "esquerda para antes do Iniciar");
        var b = Placement.Find("right", 0, 739, 1004, 1642, 8, 10);
        Eq(1624, b.End, "direita encosta na bandeja"); Eq(true, b.AlignRight, "direita alinhada");
        var c = Placement.Find("left", 0, 0, 400, 1642, 8, 0);
        Eq(408, c.Start, "icones a esquerda: vem depois deles");
        var d = Placement.Find("left", 1920, 2659, 2924, 3710, 8, 0);
        Eq(1928, d.Start, "segundo monitor");
        Eq(130.0, Placement.FitText(130, 300, 700), "texto cabe"); Eq(80.0, Placement.FitText(130, 300, 380), "texto encolhe");
        Eq(0.0, Placement.FitText(130, 300, 310), "texto some");
        var w = Placement.FindClassic("left", 0, 500, 1650, 8, 0);
        Eq(508, w.Start, "win10: depois dos icones"); Eq(130.0, Placement.FitText(130, 292, w.End - w.Start), "win10: texto aparece");
        w = Placement.FindClassic("right", 0, 500, 1650, 8, 10);
        Eq(1210, Placement.Left(w, 422), "win10: direita encosta na bandeja");
        w = Placement.FindClassic("left", 0, -1, 1650, 8, 0);
        Eq(1220, Placement.Left(w, 422), "win10 sem medida: junto a bandeja"); Eq(130.0, Placement.FitText(130, 292, w.End - w.Start), "win10 sem medida: texto aparece");
        w = Placement.FindClassic("left", 0, 1600, 1650, 8, 0);
        Eq(1350, Placement.Left(w, 292), "win10 lotado: nao cobre o relogio");
        var id = @"{0.0.0.00000000}.{abc}|\Device\HarddiskVolume3\Jogos\Novo\Novo-Win64-Shipping.exe%b{00000000-0000}";
        Eq(@"\Device\HarddiskVolume3\Jogos\Novo\Novo-Win64-Shipping.exe", AppIdentity.PathFrom(id), "mixer: caminho do app");
        Eq("", AppIdentity.PathFrom("{0.0}.{abc}|#%b#"), "mixer: sons do sistema"); Eq("", AppIdentity.PathFrom(null), "mixer: sem identificador");
        Eq(AppIdentity.Key(@"C:\Discord\app-1.0.9198\Discord.exe"), AppIdentity.Key(@"C:\Discord\app-1.0.9200\discord.exe"), "mixer: atualizacao nao vira app novo");
        Eq(false, AppIdentity.Key(@"C:\Jogos\A\Game.exe") == AppIdentity.Key(@"C:\Jogos\B\Game.exe"), "mixer: jogos com exe igual sao diferentes");
        Eq("Novo", AppIdentity.Name("BootstrapPackagedGame", @"C:\x\Novo-Win64-Shipping.exe"), "mixer: nome de jogo Unreal");
        Eq("Google Chrome", AppIdentity.Name("Google Chrome", @"C:\x\chrome.exe"), "mixer: nome comum");
        string ar, so;
        Eq(true, WindowTitle.Parse("Jay-Z - 99 Problems - Live", out ar, out so), "titulo tocando");
        Eq("Jay-Z", ar, "artista"); Eq("99 Problems - Live", so, "musica com traco");
        Eq(false, WindowTitle.Parse("Spotify Premium", out ar, out so), "titulo pausado"); Eq(false, WindowTitle.Parse("", out ar, out so), "titulo vazio");
        return fails;
    }
}

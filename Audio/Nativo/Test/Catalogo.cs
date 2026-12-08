namespace SoundNative.Test;

/// <summary>Un sonido del juego (catalogo E1, data/decompilacion/catalogo-sonidos.csv). Checkpoint 00019.</summary>
public sealed record Sonido(int Id, string Tipo, string Clase, byte[] Args, byte[][] Paquetes, int DiferidoTicks, byte[]? Diferido);

public static class Catalogo
{
    /// <summary>Clase del CSV -> tipo de la GUI: musica = BGM, sfx-nota = SFX, control-XX = CTRL.</summary>
    public static string TipoDe(string clase) => clase == "musica" ? "BGM" : clase == "sfx-nota" ? "SFX" : "CTRL";

    static byte[] Hex(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => Convert.ToByte(x, 16)).ToArray();

    /// <summary>Parte una secuencia [len][cmd][args]... en paquetes (len incluye el propio byte de largo).</summary>
    public static byte[][] Partir(byte[] b)
    {
        var r = new List<byte[]>();
        for (int i = 0; i < b.Length;)
        {
            int n = Math.Max(1, (int)b[i]);
            r.Add(b[i..Math.Min(b.Length, i + n)]);
            i += n;
        }
        return r.ToArray();
    }

    /// <summary>Columnas: id,ptr,tipo,args,cmds,clase,paquetes,diferido ('N ticks: bytes' o vacio).</summary>
    public static List<Sonido> Cargar(string csv)
    {
        var r = new List<Sonido>();
        foreach (var l in File.ReadLines(csv).Skip(1))
        {
            if (l.Trim() == "") continue;
            var c = l.Split(',');
            byte[]? dif = null; int dt = 0;
            if (c.Length > 7 && c[7].Contains(':'))
            {
                var p = c[7].Split(':');
                dt = int.Parse(p[0].Replace("ticks", "").Trim());
                dif = Hex(p[1]);
            }
            r.Add(new Sonido(int.Parse(c[0]), TipoDe(c[5]), c[5], Hex(c[3]), Partir(Hex(c[6])), dt, dif));
        }
        return r;
    }
}

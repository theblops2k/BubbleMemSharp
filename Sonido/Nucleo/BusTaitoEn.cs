// Bus del 68000 de sonido (Taito EN), mapa confirmado con la sonda MAME (Sonido/Mame/snd_mapa.txt):
//   000000-00FFFF RAM (espejo 030000)      = FF0000-FFFFFF (misma RAM compartida)
//   140000-140FFF DPRAM con el 68EC020 principal (anillo de comandos)  -> fase 1: memoria plana
//   200000-20001F ES5505 (otis)  260000-2601FF ES5510 (esp)  280000-28001F MC68681 (duart)
//   300000-30003F escritura: banco de muestras del ES5505   340000-340003 escritura: MB87078 (volumen)
//   C00000-C7FFFF programa (e21-12 pares / e21-13 impares), lineal: C00000+x = offset x (verificado en MAME)
// Fase 2: DUART (Duart68681) e interfaz host del ES5510 (Es5510Host) emulados en bytes impares.
// Fase 3: ES5505 (Es5505, registros de 16 bits por carril de byte) y banco de muestras 0x300000 (byte impar por voz).
// El resto son talones (leen 0 y registran el acceso).
namespace Sonido.Nucleo;

public sealed class BusTaitoEn : IBus68k
{
    public readonly byte[] Ram = new byte[0x10000];
    public readonly byte[] Dpram = new byte[0x1000];
    public readonly byte[] Rom;
    public readonly Dictionary<string, int> Accesos = new();       // "R ES5505 200003" -> veces
    public readonly List<string> UltimasLecturasIo = new();        // ultimas lecturas de perifericos
    public Func<long>? Paso;                                       // para anotar el paso de cada lectura
    public readonly Duart68681 Duart = new();
    public readonly Es5510Host Esp = new();
    public readonly Es5505 Otis;
    public readonly Mb87078 Mb = new();                            // fase 4: volumen (340000 control, 340002 dato)
    public bool AnotarAccesos = true;                              // false en el port: sin diccionario de accesos
    // Fase 4 (port): DPRAM compartida. Indice = (a - 0x140000) >> 1 en bytes pares (CPU principal C00000 + indice).
    // null = arreglo propio Dpram (harness).
    public Func<int, byte>? DpramLeer;
    public Action<int, byte>? DpramEscribir;

    public BusTaitoEn(byte[] programa, byte[]? e2103 = null, byte[]? e2104 = null)
    {
        Rom = programa;
        Otis = new Es5505(e2103, e2104);
        // MAME (taito_en device_reset): copia SSP y PC iniciales del programa a la RAM baja.
        Array.Copy(Rom, 0, Ram, 0, 8);
    }

    static string? Zona(uint a) => a switch
    {
        >= 0x140000 and <= 0x140FFF => "DPRAM",
        >= 0x200000 and <= 0x20001F => "ES5505",
        >= 0x260000 and <= 0x2601FF => "ES5510",
        >= 0x280000 and <= 0x28001F => "DUART",
        >= 0x300000 and <= 0x30003F => "BANCO",
        >= 0x340000 and <= 0x340003 => "MB87078",
        _ => null,
    };

    void Anotar(char rw, string zona, uint a, uint v)
    {
        if (!AnotarAccesos) return;
        string k = $"{rw} {zona} {a:X6}";
        Accesos[k] = Accesos.GetValueOrDefault(k) + 1;
        if (rw == 'R' && zona != "DPRAM")
        {
            UltimasLecturasIo.Add($"paso {Paso?.Invoke()} {k}");
            if (UltimasLecturasIo.Count > 16) UltimasLecturasIo.RemoveAt(0);
        }
    }

    public byte Read8(uint a)
    {
        if (a < 0x40000 || a >= 0xFF0000) return Ram[a & 0xFFFF];
        if (a >= 0xC00000 && a < 0xC00000 + (uint)Rom.Length) return Rom[a - 0xC00000];
        if (!AnotarAccesos)
        {
            // Camino rapido (sin anotar): mismas zonas que Zona(), por rango y sin cadenas.
            if (a >= 0x140000 && a <= 0x140FFF) return DpramLeer != null && (a & 1) == 0 ? DpramLeer((int)(a & 0xFFF) >> 1) : Dpram[a & 0xFFF];
            if (a >= 0x200000 && a <= 0x20001F) return Otis.Leer8(a);
            if ((a & 1) != 0 && a >= 0x280000 && a <= 0x28001F) return Duart.Leer((int)((a - 0x280001) >> 1));
            if ((a & 1) != 0 && a >= 0x260000 && a <= 0x2601FF) return Esp.Leer((int)((a - 0x260000) >> 1));
            return 0;
        }
        string z = Zona(a) ?? "SINMAPA";
        Anotar('R', z, a, 0);
        if (z == "DPRAM") return DpramLeer != null && (a & 1) == 0 ? DpramLeer((int)(a & 0xFFF) >> 1) : Dpram[a & 0xFFF];
        if ((a & 1) != 0 && z == "DUART") return Duart.Leer((int)((a - 0x280001) >> 1));
        if ((a & 1) != 0 && z == "ES5510") return Esp.Leer((int)((a - 0x260000) >> 1));
        if (z == "ES5505") return Otis.Leer8(a);
        return 0;
    }

    public ushort Read16(uint a)
    {
        if ((a & 1) != 0) return (ushort)((Read8(a) << 8) | Read8(a + 1));
        if (a < 0x40000 || a >= 0xFF0000) { uint i = a & 0xFFFF; return (ushort)(Ram[i] << 8 | Ram[(i + 1) & 0xFFFF]); }
        if (a >= 0xC00000 && a + 1 < 0xC00000 + (uint)Rom.Length) { uint i = a - 0xC00000; return (ushort)(Rom[i] << 8 | Rom[i + 1]); }
        return (ushort)((Read8(a) << 8) | Read8(a + 1));
    }

    public void Write8(uint a, byte v)
    {
        if (a < 0x40000 || a >= 0xFF0000) { Ram[a & 0xFFFF] = v; return; }
        if (a >= 0xC00000 && a < 0xC80000) { Anotar('W', "ROM", a, v); return; }
        if (!AnotarAccesos)
        {
            // Camino rapido (sin anotar): mismas zonas que Zona(), por rango y sin cadenas.
            if (a >= 0x200000 && a <= 0x20001F) Otis.Escribir8(a, v);
            else if (a >= 0x140000 && a <= 0x140FFF) { if (DpramEscribir != null && (a & 1) == 0) DpramEscribir((int)(a & 0xFFF) >> 1, v); else Dpram[a & 0xFFF] = v; }
            else if (a >= 0x280000 && a <= 0x28001F) { if ((a & 1) != 0) Duart.Escribir((int)((a - 0x280001) >> 1), v); }
            else if (a >= 0x260000 && a <= 0x2601FF) { if ((a & 1) != 0) Esp.Escribir((int)((a - 0x260000) >> 1), v); }
            else if (a >= 0x300000 && a <= 0x30003F) Otis.EscribirBanco8(a, v);
            else if (a >= 0x340000 && a <= 0x340003) Mb.Escribir(a, v);
            return;
        }
        string z = Zona(a) ?? "SINMAPA";
        Anotar('W', z, a, v);
        if (z == "DPRAM") { if (DpramEscribir != null && (a & 1) == 0) DpramEscribir((int)(a & 0xFFF) >> 1, v); else Dpram[a & 0xFFF] = v; }
        else if ((a & 1) != 0 && z == "DUART") Duart.Escribir((int)((a - 0x280001) >> 1), v);
        else if ((a & 1) != 0 && z == "ES5510") Esp.Escribir((int)((a - 0x260000) >> 1), v);
        else if (z == "ES5505") Otis.Escribir8(a, v);
        else if (z == "BANCO") Otis.EscribirBanco8(a, v);
        else if (z == "MB87078") Mb.Escribir(a, v);
    }

    public void Write16(uint a, ushort v)
    {
        // ES5505 por palabra: igual que los dos bytes (alto y bajo del mismo registro, mismo ciclo) en una sola escritura.
        if (!AnotarAccesos && (a & 1) == 0 && a >= 0x200000 && a <= 0x20001F) { Otis.Escribir16((int)((a - 0x200000) >> 1) & 15, v, 0xFFFF); return; }
        Write8(a, (byte)(v >> 8)); Write8(a + 1, (byte)v);
    }
}

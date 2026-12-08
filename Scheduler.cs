namespace BubbleMemories.Port;

/// <summary>
/// Planificador del sistema (traps A010 / A011 / A012, despachador 0x1005AC; EV-191). 16 ranuras de 16 bytes en 0x40001C:
/// B(+0) bit 7 en uso, bit 2 suspendida, bit 1 esperando; B(+1) ranura creadora; W(+2) frames de espera; L(+4) pila guardada.
/// Las banderas y contadores viven en la RAM emulada igual que en el original. Lo que NO se puede igualar es la pila de cada tarea
/// (0x1007D2..): aca cada tarea es un iterador de C#; "yield return n" equivale a task_wait_frames(n) y terminar el metodo a A012.
/// </summary>
public sealed class Scheduler
{
    public const uint Ranuras = 0x40001C, RanuraActual = 0x400018, IndiceActual = 0x400122;
    public const int EsperaCeder = -1;                     // "yield return EsperaCeder" = task_yield_now (0x100734)

    readonly Mem m;
    readonly IEnumerator<int>?[] co = new IEnumerator<int>?[16];
    readonly Dictionary<uint, Func<IEnumerator<int>>> rutinas = new();

    public Scheduler(Mem mem) { m = mem; }

    /// <summary>Asocia una direccion de la ROM con su traduccion.</summary>
    public void Registrar(uint direccion, Func<IEnumerator<int>> tarea) => rutinas[direccion] = tarea;

    /// <summary>A011 (0x100816): ranura 0 = primera libre desde abajo, 16 o mas = primera libre desde arriba, 1..15 = esa. Devuelve la ranura o -1.</summary>
    public int Spawn(uint f, int espera, int ranura)
    {
        int n = ranura; uint t;
        if (n == 0) { for (n = 0, t = Ranuras; n < 16 && (m.B(t) & 0x80) != 0; n++, t += 16) { } if (n == 16) return -1; }
        else if (n >= 16) { for (n = 15, t = Ranuras + 16 * 15; n >= 0 && (m.B(t) & 0x80) != 0; n--, t -= 16) { } if (n < 0) return -1; }
        else { t = Ranuras + 16 * (uint)n; if ((m.B(t) & 0x80) != 0) return -1; }
        if (!rutinas.TryGetValue(f, out var crear)) throw new NotImplementedException($"tarea 0x{f:X} sin traducir");
        m.B(t + 1, m.B(IndiceActual + 1));                  // B(0x400123): ranura de la creadora
        m.W(t + 2, (ushort)espera);
        m.B(t, 0x80);
        m.L(t + 4, m.L(0x1007D2 + 4 * (uint)n) - 84);       // tope de pila menos el marco inicial (solo por fidelidad de memoria)
        co[n] = crear();
        return n;
    }

    /// <summary>Ranura de la tarea en curso (W(0x400122)).</summary>
    public int Actual => m.W(IndiceActual);

    /// <summary>A013 (0x1006A6): mata la ranura n; no hace nada con la 0 ni con la propia. (Sin modelar: copias / llamadas diferidas y memoria de la tarea.)</summary>
    public void Kill(int n)
    {
        if (n == 0 || n == Actual) return;
        uint t = Ranuras + 16 * (uint)n;
        for (uint s = 0x4002A4; s < 0x4006A4; s += 16)       // 0x104902: borra las copias diferidas de esa tarea
            if (m.B(s + 1) == (byte)n) { m.B(s, 0); m.B(s + 1, 0); }
        m.B(t, (byte)(m.B(t) & ~0x80)); co[n] = null;
    }

    /// <summary>A015 (0x1006D2) / A017 (0x1006F6): suspende / reanuda la ranura n (bit 2 del estado; A015 no toca la propia).</summary>
    public void Suspend(int n) { if (n != m.W(IndiceActual)) m.B(Ranuras + 16u * (uint)n, (byte)(m.B(Ranuras + 16u * (uint)n) | 4)); }
    public void Resume(int n) => m.B(Ranuras + 16u * (uint)n, (byte)(m.B(Ranuras + 16u * (uint)n) & ~4));

    /// <summary>A042 (0x100762): si la ranura n esta activa la mata y mata en cadena a las que ella creo (B(+1) == n).</summary>
    public void KillTree(int n)
    {
        if ((m.B(Ranuras + 16 * (uint)n) & 0x80) == 0) return;
        Kill(n);
        for (int k = 0; k < 16; k++)
            if (k != n && m.B(Ranuras + 16 * (uint)k + 1) == n) KillTree(k);   // (k != n: el original se llamaria a si mismo sin fin con la ranura 0)
    }

    /// <summary>A041 (0x100750): palabra larga de la ranura; negativa = activa.</summary>
    public int State(int n) => (int)m.L(Ranuras + 16 * (uint)n);

    /// <summary>Mascara de ranuras en uso (bit n = ranura n), para comparar con MAME.</summary>
    public int EnUso()
    {
        int r = 0;
        for (int n = 0; n < 16; n++) if ((m.B(Ranuras + 16 * (uint)n) & 0x80) != 0) r |= 1 << n;
        return r;
    }

    /// <summary>Reinicia el planificador (todas las ranuras libres).</summary>
    public void Reset()
    {
        for (int n = 0; n < 16; n++)
        {
            co[n] = null;
            uint t = Ranuras + 16u * (uint)n;
            for (uint i = 0; i < 16; i++) m.B(t + i, 0);
        }
        m.W(IndiceActual, 0); m.L(RanuraActual, Ranuras);
    }

    /// <summary>0x1005AC: una pasada por las 16 ranuras.</summary>
    public void Dispatch()
    {
        m.W(IndiceActual, 0);
        for (m.L(RanuraActual, Ranuras); m.W(IndiceActual) < 16; m.L(RanuraActual, m.L(RanuraActual) + 16), m.W(IndiceActual, (ushort)(m.W(IndiceActual) + 1)))
        {
            uint t = m.L(RanuraActual); int n = m.W(IndiceActual); byte f = m.B(t);
            if ((f & 0x80) == 0 || (f & 4) != 0) continue;  // libre o suspendida
            if ((f & 2) != 0)
            {
                ushort w = (ushort)(m.W(t + 2) - 1); m.W(t + 2, w);
                if (w != 0) continue;
                m.B(t, (byte)(m.B(t) & ~2));
            }
            var c = co[n] ?? throw new InvalidOperationException($"ranura {n} en uso sin tarea");
            if (c.MoveNext())
            {
                if (c.Current != EsperaCeder) { m.W(t + 2, (ushort)c.Current); m.B(t, (byte)(m.B(t) | 2)); }   // A010
            }
            else { m.B(t, (byte)(m.B(t) & ~0x80)); co[n] = null; }                                             // A012
        }
    }
}

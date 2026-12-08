namespace SoundNative;

/// <summary>
/// Modelo minimo del ES5505 para el fin de voz (checkpoint 00009, definido en 00008 paso 10). El driver detecta el fin de una
/// muestra de un disparo leyendo el CR (C19770: STOP0=1 y STOP1=0 -> reset de la voz). Segun MAME es5506.cpp
/// (es5505_device::reg_write_low, generate_pcm, check_for_end_forward): cada muestra, si CR&amp;3 == 0, accum += fc y si
/// accum &gt; end en modo sin bucle (LPE=BLE=0) el chip pone STOP0. Unidades internas = registro &lt;&lt; 2 (ACC &amp; 1FFFFFFF,
/// END &amp; 1FFFFFE0), fc = (FC &amp; FFFE) &lt;&lt; 1; frecuencia de muestra = (30.47618 MHz / 2) / (16 * 32 voces) = 29761 Hz.
/// No modela bucles, IRQ (direccion inversa sin bucle: si, desde 00024) ni envolventes del chip (voces asi no terminan solas: se cuentan en SinModelo).
/// Tiempo: el nativo sella al inicio del tick de 1 ms; MAME arranca la voz ~800 us despues del tick (tarea FB54) y la lee
/// ~365 us despues (ranura FB80) (HIPOTESIS medida en ids 1/124/233, 00008 pasos 1 y 10).
/// </summary>
public sealed class Es5505Chip
{
    public const long Frecuencia = 15238090 / 512;
    public const long DesfaseArranqueUs = 800;
    public const long DesfaseLecturaUs = 365;
    /// <summary>Escrituras de FC durante la voz (servicio en las ranuras FB80): MAME ~+500 us tras el tick (medido en 082:
    /// +525..+562 us, 00013 paso 7).</summary>
    public const long DesfaseFcUs = 500;

    readonly long[] tArranque = new long[32];
    // Avance con FC variable (00013 paso 8): el chip suma el FC vigente en cada muestra; STOP0 cuando el recorrido acumulado
    // supera END-ACC. pos = unidades recorridas hasta la muestra sUlt; fc = FC vigente desde sUlt; dist &lt; 0 = sin modelo.
    readonly long[] dist = new long[32], pos = new long[32], sUlt = new long[32], fcv = new long[32];
    /// <summary>Arranques de voces en modos no modelados (bucle, direccion inversa, fc = 0).</summary>
    public int SinModelo;

    public Es5505Chip(Bus bus)
    {
        Array.Fill(dist, -1);
        bus.CrEscrito = CrEscrito;
        bus.FcEscrito = FcEscrito;
        bus.ChipEs5505 = Leer;
    }

    void CrEscrito(Bus b, int voz, ushort antes, ushort cr)
    {
        if ((cr & 3) != 0) { dist[voz] = -1; return; }
        if ((antes & 3) == 0) return;                       // ya corria: sin cambio de estado
        int p = (b.Es5505Pagina & 0x1F) * 16;
        long acc = (((long)b.Es5505Host[p + 0xA] << 16 | b.Es5505Host[p + 0xB]) & 0x1FFFFFFF) << 2;
        long end = (((long)b.Es5505Host[p + 4] << 16 | b.Es5505Host[p + 5]) & 0x1FFFFFE0) << 2;
        long fc = (long)(b.Es5505Host[p + 1] & 0xFFFE) << 1;
        if ((cr & 0x18) != 0 || fc == 0) { dist[voz] = -1; SinModelo++; return; }
        tArranque[voz] = b.TiempoUs + DesfaseArranqueUs;
        // 00024 D2: DIR=1 (0x40) sin bucle = es5505 check_for_end_reverse: STOP0 cuando acc < START.
        long start = (((long)b.Es5505Host[p + 2] << 16 | b.Es5505Host[p + 3]) & 0x1FFFFFE0) << 2;
        if ((cr & 0x40) != 0) dist[voz] = acc < start ? 0 : acc - start - 1;   // pos &gt; acc-start-1 == acc-pos &lt; start
        else dist[voz] = acc > end ? 0 : end - acc;            // muestra s para: s*fc &gt; dist (= (end-acc)/fc + 1 con FC fijo)
        pos[voz] = 0; sUlt[voz] = 0; fcv[voz] = fc;
    }

    long Muestra(Bus b, int voz, long desfaseUs) => Math.Max(0, (b.TiempoUs + desfaseUs - tArranque[voz]) * Frecuencia / 1000000);

    void FcEscrito(Bus b, int voz, ushort fc)
    {
        if (dist[voz] < 0) return;
        long s = Math.Max(sUlt[voz], Muestra(b, voz, DesfaseFcUs));
        pos[voz] += (s - sUlt[voz]) * fcv[voz];
        sUlt[voz] = s;
        fcv[voz] = (long)(fc & 0xFFFE) << 1;
    }

    void Leer(Bus b, int voz)
    {
        if (dist[voz] < 0) return;
        if (b.TiempoUs + DesfaseLecturaUs < tArranque[voz]) return;
        long s = Math.Max(sUlt[voz], Muestra(b, voz, DesfaseLecturaUs));
        if (pos[voz] + (s - sUlt[voz]) * fcv[voz] <= dist[voz]) return;
        b.Es5505Cr[voz] |= 1;                               // STOP0
        dist[voz] = -1;
    }
}

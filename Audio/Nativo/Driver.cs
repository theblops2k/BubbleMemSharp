namespace SoundNative;

/// <summary>Rutina del driver aun no traducida (se registra como evento "pendiente"; nunca se interpreta el 68000).</summary>
public sealed class NoTraducido(uint addr, string motivo) : Exception($"rutina {addr:X6} no traducida: {motivo}")
{
    public uint Addr { get; } = addr;
}

/// <summary>Evento observable del driver nativo (para pruebas y para los motores de chip de E3/E4).</summary>
/// <param name="Tipo">"despacho" (handler del parser), "cola" (mensaje encolado con trap #9), "pendiente" (NoTraducido),
/// "rechazo" (paquete rechazado por el parser), "liberado" (mensaje devuelto con trap #12 sin consumir).</param>
public readonly record struct Evento(string Tipo, uint A, uint B, string Datos);

/// <summary>
/// Driver de sonido traducido rutina por rutina desde la ROM e21-12/e21-13 (68000). Cada metodo SubXXXXXX corresponde a la
/// rutina en 0xXXXXXX de data/decompilacion/snd_flujo.asm. Los registros del 68000 son campos (D0..D7, A0..A6) porque las
/// rutinas se pasan datos por registros; la pila del 68000 NO se emula (se usan locales de C#), por eso la RAM de pilas
/// (0xFE00-0xFFFF y pilas de tarea) no es comparable con MAME.
/// </summary>
public sealed partial class Driver
{
    public readonly Bus M;
    public readonly List<Evento> Eventos = new();

    // Registros del 68000 (32 bits).
    uint D0, D1, D2, D3, D4, D5, D6, D7;
    uint A0, A1, A2, A3, A4, A5, A6;

    /// <summary>00065 paso 2 (diagnostico, null por defecto): una linea por mensaje de FB3E con contadores de trabajo.</summary>
    public TextWriter? DiagFb3e;
    int dPista, dEvento, dVozNota, dOn, dOff, dCtx, dFin;

    public Driver(Bus m) { M = m; ModeloCpu = Environment.GetEnvironmentVariable("SN_MODELO_CPU") == "1"; }

    /// <summary>00057 paso 4: modelo de tiempo de CPU por tick (solo FB80 por ahora). Apagado por defecto
    /// (activar con SN_MODELO_CPU=1 hasta validar con la bateria). Costes medidos en 00057 pasos 1-2 (trazas MAME).</summary>
    public bool ModeloCpu;
    /// <summary>us de CPU restantes del tick (negativo = deuda que se arrastra al tick siguiente).</summary>
    public int CpuUs;
    public const int UsTick = 1000;
    static int EnvInt(string n, int d) => int.TryParse(Environment.GetEnvironmentVariable(n), out int v) ? v : d;   // calibracion sin rebuild
    // 00066: costes de CPU (us) medidos en MAME 0.289 con la captura A1 (00063-00065; data/referencia-mame/a1). Reemplazan los de 00057.
    public static readonly int UsIrq = EnvInt("SN_US_IRQ", 105), UsReeleccion = EnvInt("SN_US_REELEC", 38), UsPaso = EnvInt("SN_US_PASO", 27);
    public static readonly int UsFb3eBase = EnvInt("SN_US_FB3E", 218), UsFb3ePieza = EnvInt("SN_US_FB3E_PIEZA", 130), UsFb3ePista = EnvInt("SN_US_FB3E_PISTA", 16),
        UsFb3eEvento = EnvInt("SN_US_FB3E_EVENTO", 27), UsFb3eVozNota = EnvInt("SN_US_FB3E_VOZNOTA", 11), UsFb3eNota = EnvInt("SN_US_FB3E_NOTA", 5);
    public static readonly int UsFb54Base = EnvInt("SN_US_FB54", 183), UsFb54Arranque = EnvInt("SN_US_FB54_ARR", 179), UsFb54Escr = EnvInt("SN_US_FB54_ESCR", 34);
    public static readonly int UsFb6A = EnvInt("SN_US_FB6A", 44);
    public static readonly int UsFb80Base = EnvInt("SN_US_FB80", 200), UsFb80Rampa = EnvInt("SN_US_FB80_RAMPA", 240), UsFb80Df4 = EnvInt("SN_US_FB80_DF4", 240);
    /// <summary>g(voces sonando) del coste de ranura FB80 (00064 paso 2, 153): umbral de voces -> us.</summary>
    static readonly (int voces, int us)[] UsFb80Voces = { (16, 41), (20, 91), (24, 106), (28, 272) };
    int VocesSonando() { int n = 0; for (int v = 0; v < 32; v++) if ((M.Es5505Cr[v] & 3) == 0) n++; return n; }
    /// <summary>Arranques de voz: voces (&lt; 20) parada antes de la llamada y sonando despues (aproximacion por estado de CR).</summary>
    int ArranquesDesde(int i0, ushort[] crAntes)
    {
        int n = 0;
        for (int v = 0; v < 32; v++) if ((crAntes[v] & 3) != 0 && (M.Es5505Cr[v] & 3) == 0) n++;
        return n;
    }
    // 00078 paso 5: deuda de FB54 que retiene a FB80. MODELO MEDIDO, no traduccion ROM (evidencia
    // Checkpoints/evidencia/00078-paso-04-decision.txt): en MAME FB80 itera 1 vez por tick; tras una rafaga de FB54 hay un
    // tramo de 2,3-2,9 ms + 1,36-1,51 ms por arranque de voz sin FB80, y esas iteraciones no se recuperan.
    // Opt-in SN_CON_DEUDA=1 (00078 paso 7: variante A 15 FALLO, B 8 FALLO y BGM med .9149<.9179; default = catch-up de 00010). FB3E/FB6A no generan deuda aqui (no medido por separado).
    static readonly bool ConDeuda = Environment.GetEnvironmentVariable("SN_CON_DEUDA") == "1";   // 00078 paso 7: apagada por defecto (A y B regresionan)
    static readonly bool DeudaTope = Environment.GetEnvironmentVariable("SN_DEUDA_TOPE") == "1";   // 00078 paso 7: variante A
    static readonly int UsDeudaFb54Base = int.TryParse(Environment.GetEnvironmentVariable("SN_DEUDA_BASE"), out var db) ? db : 1600;   // 00078 p8: FB54 0,3..0,8 + FB3E 0,7..1,25 ms (sin FB80 propia)
    static readonly int UsDeudaFb54Arranque = int.TryParse(Environment.GetEnvironmentVariable("SN_DEUDA_B"), out var dk) ? dk : 1450;   // 00078 p8: FB54 1,14..1,24 + FB3E 0,16..0,31 ms por B
    int DeudaFb54Us;                                                // se paga a UsTick por tick; > 0 = tick sin FB80
    // 00081 paso 6: retardo de `03 81`. MODELO MEDIDO en MAME, no traduccion ROM (evidencia
    // Checkpoints/evidencia/00081-paso-02-causa-81-89.txt): tras procesar 03 81, FB3E ocupa la CPU 7,36 ms; FB54/FB6A/FB80
    // no corren hasta entonces. SN_RETARDO_0381=1 / SN_SIN_RETARDO_0381=1 (default decidido en paso 6, ver abajo).
    const int UsRetardo0381 = 7360;
    // 00082 p8: SN_FB80_PONERDIA=1 -> tras un bloqueo de FB80 la puesta al dia es de 2 ranuras por tick como maximo.
    // Modelo medido (RAM MAME f300-f303, 03 20 0A): 9 ranuras en f301 (1 + bloqueo 12 ticks + 4x2) y 25 en f302 (8x2 + 9x1). No ROM.
    static readonly bool Fb80PonerDia = Environment.GetEnvironmentVariable("SN_FB80_PONERDIA") == "1";
    static readonly int TopeFb80 = int.TryParse(Environment.GetEnvironmentVariable("SN_FB80_PONERDIA_TOPE"), out var tpd) ? tpd : 2;
    static readonly int TopeFb80Tras0381 = int.TryParse(Environment.GetEnvironmentVariable("SN_R0381_TOPE"), out var rt) ? rt : 0x4000;
    static readonly int UsCola0381 = int.TryParse(Environment.GetEnvironmentVariable("SN_R0381_COLA"), out var rc) ? rc : 12600;   // paso 2: FB80 al dia en 8,4-12,6 ms
    static readonly bool DbgR0381 = Environment.GetEnvironmentVariable("SN_DBG_R0381") == "1";
    static readonly bool Retardo0381 = Environment.GetEnvironmentVariable("SN_RETARDO_0381") == "1"
        && Environment.GetEnvironmentVariable("SN_SIN_RETARDO_0381") != "1";
    long FinRetardo0381 = long.MinValue;
    long UsPresupuestoCarga = -1;   // 00104 p9: duracion de la carga del 03 81 por ciclos (SN_CPU_PRESUPUESTO)                           // M.TiempoUs hasta el que FB3E retiene la CPU
    // 00082 paso 4: retardo de visibilidad de la pieza nueva. MODELO MEDIDO en MAME, no traduccion ROM (evidencia
    // Checkpoints/evidencia/00082-paso-03-comparar.txt): tras 03 81 FB3E tarda ~6,36 ms en crear la pieza (C12A62) y
    // C12E3E hace su primer incremento a +6,55 ms del paquete; el nativo la crea y la cuenta en el tick siguiente
    // (primer 0E -5,09 ms). Con el despacho cuantizado al tick, 6000 us = 5 IRQ sin contar la pieza nueva.
    // Default activo desde 00082 paso 9 (bateria 4 FALLO, comandosb 7/8, m77 sin regresion); SN_SIN_RETARDO_PIEZA=1 apaga; SN_RETARDO_PIEZA_US ajusta. 00085 p2: limitado a canciones 1C,20-22 (ver RetardoCancion).
    static readonly bool RetardoPieza = Environment.GetEnvironmentVariable("SN_SIN_RETARDO_PIEZA") != "1";
    static readonly int UsRetardoPieza = int.TryParse(Environment.GetEnvironmentVariable("SN_RETARDO_PIEZA_US"), out var rp) ? rp : 6000;
    // 00082 p5: residuo 0E->key-on 1,2-1,4 ms en MAME (C132BC + FB54, paso 3); SN_DIFERIR_FB54=1 corta el tick tras FB3E
    // si un 0E hizo key-on (dOn > 0), FB54/FB80 pasan al tick siguiente (solo con SN_RETARDO_PIEZA=1). Modelo medido, no ROM.
    // Medido 00082 p5 (comandosb b161): key-on -1324 -> -324 us, fuera de [-1000,1036] 343 -> 295; opt-in.
    // 00085 p2: MAME tarda 6,36 ms (03 81 -> C12A62) en canciones 1C,20-22 y 7,89 ms en el resto (tareas EE92/EE9A, sin modelar);
    // el retardo de 6000 us solo mejora el grupo 6,36 ms (comandosb, cmd 81/89) y empeora 158/166/153: se limita a ese grupo.
    // SN_RETARDO_PIEZA_TODAS=1 vuelve a aplicarlo a todas las canciones (default 00082).
    static readonly bool RetardoPiezaTodas = Environment.GetEnvironmentVariable("SN_RETARDO_PIEZA_TODAS") == "1";
    bool RetardoCancion = true;   // 00085 p2: ultima 03 81 en grupo 6,36 ms (tambien condiciona SN_DIFERIR_FB54)
    public long Lect81;   // 00085 p4: lecturas de bus en el ultimo 03 81 (coste de arranque)
    // 00085 p4: causa medida en MAME (sonda_pc): 03 81 -> C12A62 = ~1,9 ms + coste de CPU del arranque de eventos (EE92/EE9A,
    // rutinas C13FF8..C148EA, ~2,94 accesos/us). En el nativo el coste se ve en lecturas de bus de Cmd81: 2428 (1C,20-22, MAME 6,36 ms)
    // vs 3380-3422 (resto, MAME 7,89 ms). El retardo de pieza solo ayuda al grupo de arranque corto: umbral entre ambos.
    // SN_RETARDO_LISTA=1 usa la lista fija de canciones (00085 p2) en vez del umbral.
    const long UmbralLect81 = 2900;
    // 00086 p2 (modelo medido, 00086 paso 1): EE92/EE9A ocupan la CPU tras 03 81 durante base + k*Lect81 us
    // (c81: Lect81 2428 -> 4753 us; cancion 07: 3382 -> 6291 us => k 1,61 us/lectura, base 840 us). Mientras dura, FB54/FB80 no
    // corren (reusa FinRetardo0381) y luego FB80 se pone al dia con 2 ranuras por tick (MAME reanuda paso a paso). SN_OCUPACION_81=1.
    static readonly bool Ocupacion81 = Environment.GetEnvironmentVariable("SN_OCUPACION_81") == "1";
    const long UsOcupBase = 840;
    const double UsOcupPorLect = 1.61;
    const int TopeFb80Ocupacion = 2;
    // 00086 p3 (fase B, medido 00086 paso 1 en 153): cada TCB de pista que arranca (key-on) ocupa la CPU ~1,22-1,59 ms seguidos;
    // con SN_OCUPACION_PISTAS=1 un mensaje 0E con key-on retiene los mensajes siguientes y FB54/FB80 ese tiempo (SN_US_PISTA ajusta).
    // 00087 p3 (medido 00087 pasos 1-2, 153 en MAME): cada nota ON (FB54 tipo 0, C16F86) ocupa la CPU ~1,24 ms con ~24 escrituras E
    // (~52 us por E incluida la logica). SN_OCUPACION_NOTAS=1: reloj virtual FinNotaOn (sub-tick, acumulativo); FB54 no toma mas
    // mensajes y FB80 no corre hasta FinNotaOn; luego FB80 max TopeFb80Ocupacion ranuras/tick. SN_US_NOTA_FIJO=us usa coste fijo.
    static readonly bool OcupNotas = Environment.GetEnvironmentVariable("SN_OCUPACION_NOTAS") == "1";
    const int UsNotaBase = 0;
    static readonly int UsNotaPorE = int.TryParse(Environment.GetEnvironmentVariable("SN_US_NOTA_POR_E"), out var upe) ? upe : 20;   // 00087 p4: barrido 20/35/52 en 148,153,154,158: 20 sin regresion (154 env -0.029)
    static readonly int UsNotaFija = int.TryParse(Environment.GetEnvironmentVariable("SN_US_NOTA_FIJO"), out var unf) ? unf : 0;
    long FinNotaOn = long.MinValue;
    // 00089 p1: con cuantizacion por tick cualquier coste > 0 retrasaba la nota siguiente 1 tick entero (159/164 igual con 5..20 us/E).
    // SN_NOTAS_SUBTICK=1: varias notas ON en el mismo tick mientras el reloj virtual no pase del fin del tick (presupuesto sub-tick).
    static readonly bool NotasSubTick = Environment.GetEnvironmentVariable("SN_NOTAS_SUBTICK") == "1";
    const long UsTickNotas = 1000;
    // 00087 p4: SN_NOTAS_FB80 = 0 FB80 no se retiene, 1 retenida sin tope posterior, 2 (defecto) retenida + tope 2 ranuras/tick.
    static readonly int NotasFb80 = int.TryParse(Environment.GetEnvironmentVariable("SN_NOTAS_FB80"), out var nf) ? nf : 2;
    long FinColaNotas = long.MinValue;
    static readonly bool OcupPistas = Environment.GetEnvironmentVariable("SN_OCUPACION_PISTAS") == "1";
    static readonly int UsOcupPista = int.TryParse(Environment.GetEnvironmentVariable("SN_US_PISTA"), out var up) ? up : 1250;
    static readonly bool RetardoPorLista = Environment.GetEnvironmentVariable("SN_RETARDO_LISTA") == "1";
    static bool CancionRetardo6ms(byte c) => c == 0x1C || (c >= 0x20 && c <= 0x22);
    static readonly bool DiferirFb54 = Environment.GetEnvironmentVariable("SN_SIN_DIFERIR_FB54") != "1";   // default activo desde 00082 p9
    bool DiferirFb54Tick;
    readonly Dictionary<uint, long> PiezaVisibleDesde = new();     // cabecera A2 -> M.TiempoUs desde el que C12E3E la cuenta

    /// <summary>00066 P4: FB6A (TareaFundido) cobra 27 + 44 cuando corre.</summary>
    void TareaFundidoCpu() { if (TareaFundido() && ModeloCpu) CpuUs -= UsPaso + UsFb6A; }
    /// <summary>00066: corre FB54 (TareaMotor) cobrando 27 + 183 + 179*arranques + 34*escrituras si hizo trabajo.</summary>
    void TareaMotorCpu()
    {
        // 00104 p6: C16E8E (cuerpo de FB54 reanudado tras trap, sin Sub_) = 498 ciclos por rafaga de key-on, medido igual en c81/n1/124/233
        if (CpuCiclos.Presupuesto) { int ip = M.Es5505.Count; var crp = (ushort[])M.Es5505Cr.Clone(); TareaMotorCpuCuerpo(); if (ArranquesDesde(ip, crp) > 0) CpuCiclos.KeyOnFb54(M); return; }
        TareaMotorCpuCuerpo();
    }

    void TareaMotorCpuCuerpo()
    {
        if (!ModeloCpu && !ConDeuda) { TareaMotor(); return; }
        int i0 = M.Es5505.Count; var cr0 = (ushort[])M.Es5505Cr.Clone();
        TareaMotor();
        int e = M.Es5505.Count - i0;
        if (e > 0 && ConDeuda) DeudaFb54Us += (DeudaFb54Us <= 0 ? UsDeudaFb54Base : 0) + UsDeudaFb54Arranque * ArranquesDesde(i0, cr0);
        if (e > 0 && ModeloCpu) CpuUs -= UsPaso + UsFb54Base + UsFb54Arranque * ArranquesDesde(i0, cr0) + UsFb54Escr * e;
    }

    // ---------------- ayudantes de registros ----------------
    static uint Sx16(uint v) => (uint)(short)(ushort)v;              // movea.w / extension de signo de word
    static uint SetB(uint r, uint v) => (r & 0xFFFFFF00) | (v & 0xFF);   // escritura .b en registro
    static uint SetW(uint r, uint v) => (r & 0xFFFF0000) | (v & 0xFFFF); // escritura .w en registro
    static uint Wd(uint r) => r & 0xFFFF;

    // Accesos $xxxx.w (direccion absoluta corta con extension de signo -> RAM por el espejo 0xFF0000).
    byte RB(uint abs) => M.R8(Sx16(abs));
    ushort RW(uint abs) => M.R16(Sx16(abs));
    uint RL(uint abs) => M.R32(Sx16(abs));
    void WB(uint abs, long v) => M.W8(Sx16(abs), (byte)v);
    void WW(uint abs, long v) => M.W16(Sx16(abs), (uint)v);
    void WL(uint abs, long v) => M.W32(Sx16(abs), (uint)v);

    // ---------------- kernel de mensajes (TRAP) ----------------

    /// <summary>TRAP #3 (C10BC0): toma un nodo de la lista libre $136 en A5; $14D = en uso, $14E = maximo.</summary>
    void Trap3()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 3);   // 00103 p3
        A5 = Sx16(RW(0x136));
        D0 = SetW(D0, A5);
        if (Wd(A5) == 0) throw new NoTraducido(0xC10BCC, "lista libre agotada: trap #0 error -0x70");
        WW(0x136, M.R16(A5));
        M.W16(A5, 0);
        WB(0x14D, RB(0x14D) + 1);
        D0 = SetB(D0, RB(0x14D));
        if ((byte)D0 > RB(0x14E)) WB(0x14E, D0);
    }

    /// <summary>TRAP #4 (C10BEA), tambien TRAP #12/#13/#14 (mismo vector): devuelve el nodo A5 a la lista libre.</summary>
    void Trap4()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 4);   // 00103 p3
        A0 = Sx16(RW(0x136));
        WW(0x136, A5);
        M.W16(A5, A0);
        WB(0x14D, RB(0x14D) - 1);
    }

    /// <summary>TRAP #9 (C10C80): encola el mensaje A5 en la cola A1 (+2 flags bit7 = tarea esperando, +A entrega directa,
    /// +E cabeza, +10 cola).</summary>
    void Trap9()
    {
        if (CpuCiclos.Presupuesto) CpuCiclos.Trap(M, 9);   // 00103 p3
        D0 = SetW(D0, M.R16(A1 + 0x10));
        if (Wd(D0) != 0)
        {
            A0 = Sx16(D0);
            M.W16(A0, A5);
            M.W16(A1 + 0x10, A5);
        }
        else if ((M.R8(A1 + 2) & 0x80) != 0 && M.R16(A1 + 0xA) == 0)
            M.W16(A1 + 0xA, A5);
        else
        {
            M.W16(A1 + 0xE, A5);
            M.W16(A1 + 0x10, A5);
        }
        D0 = 7;
        M.W16(A5, 0);
        M.W8(A1 + 2, (byte)(M.R8(A1 + 2) & 0x7F));
        Eventos.Add(new Evento("cola", A1 & 0xFFFF, A5 & 0xFFFF, Hex(A5, 8)));
    }

    /// <summary>Bytes del paquete DPRAM cuyo byte de largo esta en el offset*2 <paramref name="off"/>.</summary>
    public string Paquete(uint off)
    {
        int n = Math.Max(1, (int)M.Dpram[(off & 0x7FE) >> 1]);
        var s = new System.Text.StringBuilder();
        for (int k = 0; k < n; k++) s.Append(k == 0 ? "" : " ").Append(M.Dpram[((off + 2 * (uint)k) & 0x7FE) >> 1].ToString("X2"));
        return s.ToString();
    }

    string Hex(uint a, int n)
    {
        var s = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++) s.Append(i == 0 ? "" : " ").Append(M.R8(a + (uint)i).ToString("X2"));
        return s.ToString();
    }

    // ---------------- recepcion DPRAM (IRQ del contador DUART, 1 tick = 1000 us medido) ----------------

    /// <summary>C110C2: copia volumen DPRAM 0x7F8..0x7FB al MB87078, lee UN paquete del ring y lo encola como mensaje.</summary>
    public void Sub_C110C2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC110C2); /* CIC00092 */
        A1 = 0x140000;
        A0 = 0x340000;
        D0 = M.R32Movep(A1 + 0xFF0);
        D1 = 7;
        do
        {
            M.W8(A0, (byte)D1);
            M.W8(A0 + 2, (byte)D0);
            D0 >>= 8;
            D1 = SetW(D1, D1 - 1);
        } while (Wd(D1) >= 4);
        if (M.R8(A1 + 0x910) != 0)
        {
            M.W8(A1 + 0x904, 0);   // RAREZA: solo el byte alto del indice de lectura
            M.W8(A1 + 0x910, 0);
            Trap3();
            M.W16(A5 + 4, 0xFFFF);
            goto Post1;
        }
        D1 = 0;
        D1 = SetW(D1, M.R16Movep(A1 + 0x904));
        D0 = SetW(D0, M.R16Movep(A1 + 0x900));
        if (CpuCiclos.Presupuesto && (Wd(D1) != Wd(D0))) CpuCiclos.Bloque(M, 0xC1111C); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (Wd(D1) != Wd(D0))) CpuCiclos.Bloque(M, 0xC1110E); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (Wd(D1) != Wd(D0))) CpuCiclos.Bloque(M, 0xC11100); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (Wd(D1) == Wd(D0))) CpuCiclos.Bloque(M, 0xC11100, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC1117C); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC110E4, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC110D4); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC110D4, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC110D4, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC110D4, true); /* CIC00101 */
        if (Wd(D1) == Wd(D0)) return;
        A2 = A1;
        D2 = SetB(D2, M.R8(A2 + Sx16(D1)));
        Trap3();
        M.W16(A5 + 4, D1);
        D0 = 0;
        for (;;)
        {
            D1 = SetW(D1, D1 + 2);                                  // C11146
            if (Wd(D1) >= 0x800) D1 = SetW(D1, 0);
            M.W16Movep(A1 + 0x904, D1);
            D2 = SetB(D2, D2 - 1);                                  // C11154 subq.b / bne
            if ((byte)D2 == 0) break;
            if ((byte)D0 == 0) { D0 = SetB(D0, M.R8(A2 + Sx16(D1))); A0 = 0x15A; }
            else if ((byte)D0 == 0x10)
            {
                M.W8(A0, M.R8(A2 + Sx16(D1)));                     // cmd 0x10: [direccion.l][datos...] = escritura directa
                A0++;
                if (A0 == 0x15E) A0 = RL(0x15A);
            }
        }
        if ((byte)D0 < 0x80)
        {
            if ((byte)D0 == 0x10) return;                           // RAREZA: el mensaje tomado con trap #3 no se libera
            M.W16(A5 + 2, 0xB408);
            A1 = 0xFFFFFB12;
            Trap9();
            return;
        }
    Post1:
        M.W16(A5 + 2, 1);
        A1 = 0xFFFFFB3E;
        Trap9();
    }

    // ---------------- tarea de mensajes (C13292) ----------------

    /// <summary>
    /// Toma el siguiente mensaje de la cola FB3E. HIPOTESIS (scheduler C10AC4 no traducido): el mensaje entregado en +A se
    /// consume y se limpia; si no, se saca de la cabeza +E como hace TRAP #6 (C10C1E).
    /// </summary>
    uint TomarMensajeFB3E()
    {
        const uint q = 0xFFFFFB3E;
        uint a = M.R16(q + 0xA);
        if (a != 0) { M.W16(q + 0xA, 0); return Sx16(a); }
        uint h = M.R16(q + 0xE);
        if (h == 0) { M.W8(q + 2, (byte)(M.R8(q + 2) | 0x80)); return 0; }
        M.W16(q + 0xE, M.R16(Sx16(h)));
        if (M.R16(q + 0xE) == 0) M.W16(q + 0x10, 0);
        return Sx16(h);
    }

    /// <summary>C11292: si $D6A8 != 0 envia un byte del ring $D684..$D6A3 (lectura $D6A6) a THRB; al vaciarse
    /// limpia bit 1 de $FB14. Cola vacia o recien vaciada: CRB = 08 (TX B off).</summary>
    public void Sub_C11292()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11292); /* CIC00092 */
        if (RB(0xD6A8) != 0)
        {
            uint a0 = RW(0xD6A6);
            M.W8(0x280017, RB(a0++));                               // THRB
            if ((a0 & 0xFFFF) >= 0xD6A4) a0 = 0xD684;
            WW(0xD6A6, a0);
            WB(0xD6A8, RB(0xD6A8) - 1);
            if (RB(0xD6A8) != 0) return;
            WB(0xFB14, RB(0xFB14) & ~2);
        }
        M.W8(0x280015, 0x08);                                       // C112C0 CRB
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC112C8); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC112C0); /* CIC00101 */
    }

    /// <summary>C1123E (TRAP #10): encola D2 en el ring serie ($D6A4 escritura) y habilita TX B (CRB = 04).
    /// Cola llena: MAME espera en C10A82 (no traducido); aqui se descarta el byte y se anota un Evento.</summary>
    public void Sub_C1123E(byte d2)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1123E); /* CIC00092 */
        if (RB(0xD6A8) >= 0x20) { Eventos.Add(new Evento("serie-llena", 0xD6A8, d2, "C10A82 no traducido: byte descartado")); return; }
        uint a0 = RW(0xD6A4);
        WB(a0++, d2);
        if ((a0 & 0xFFFF) >= 0xD6A4) a0 = 0xD684;
        WW(0xD6A4, a0);
        WB(0xD6A8, RB(0xD6A8) + 1);
        M.W8(0x280015, 0x04);                                       // CRB: TX B on
    }

    /// <summary>Un tick del driver: IRQ (C110C2) y luego la tarea de mensajes consume lo encolado (C13292/C132A2).</summary>
    public void Tick() { if (CpuCiclos.Presupuesto) CpuCiclos.InicioTick(M, CpuCiclos.PresupuestoEsp && (CorrutinaEsp is { Activa: true } || M.TiempoUs < FinRetardo0381)); TickCuerpo(); if (CpuCiclos.Presupuesto) CpuCiclos.FinTick(M); M.Seccion = "fuera"; }   // 00102 p11   // 00082 p1: etiqueta de seccion

    void TickCuerpo()
    {
        if (ModeloCpu) CpuUs = Math.Min(CpuUs + UsTick, UsTick);   // 00057: deuda del tick anterior se arrastra
        M.Seccion = "C10DA0";
        try { Sub_C10DA0(); }                                       // temporizadores de tareas (00008)
        catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0, e.Message)); }
        M.Seccion = "FB28";
        PlanificarFrame();                                          // C10AD6 por frame, solo FB28 (00048)
        // C10E06: reloj de piezas del secuenciador (00014).
        M.Seccion = "C12E3E";
        try { if ((sbyte)RB(0xCFE8) >= 0) Sub_C12E3E(); }
        catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0, e.Message)); }
        Sub_C11292();                                               // C10E14: cola serie $D6A8 -> DUART canal B (00054)
        M.Seccion = "C110C2";
        Sub_C110C2();
        if (ModeloCpu) CpuUs -= UsIrq + UsReeleccion;                // 00066 P1: IRQ + re-eleccion
        for (uint m; M.TiempoUs >= FinRetardo0381 && (m = TomarMensajeFB3E()) != 0;)   // 00081 p6: mensajes en cola hasta fin del retardo
        {
            A5 = m;
            M.Seccion = $"FB3E-{M.R16(m + 2):X}";
            if (CpuCiclos.Presupuesto) { CpuCiclos.Cambio(M); CpuCiclos.Cambio(M); }   // 00103 p3: 2 cambios de $134 por mensaje (entrar/salir de FB3E)
            ushort tipo = M.R16(A5 + 2);
            if (CpuCiclos.Presupuesto) CpuCiclos.Mensaje(M, tipo);   // 00103 p1: C13272 + C132A2
            dPista = dEvento = dVozNota = dOn = dOff = dCtx = dFin = 0;   // 00065 diag FB3E (por mensaje)
            try
            {
                if (tipo == 1) Sub_C12EA8();                        // C132A2: tipo 1 -> C12EA8
                else if (tipo == 0xE) Sub_C132BC();                 // reloj del secuenciador (00014)
                else throw new NoTraducido(0xC133B6, $"mensaje tipo {tipo:X4}");
            }
            catch (NoTraducido e)
            {
                Eventos.Add(new Evento("pendiente", e.Addr, tipo, e.Message));
                A5 = m;
                if (tipo != 0xE) Trap4();                           // 0x0E: C14A94 ya libero el mensaje
            }
            if (ModeloCpu) CpuUs -= UsPaso + UsFb3eBase + (dPista > 0 ? UsFb3ePieza : 0) + UsFb3ePista * dPista + UsFb3eEvento * dEvento
                + UsFb3eVozNota * dVozNota + UsFb3eNota * (dOn + dOff);    // 00066 P2: FB3E por contadores nativos
            if (DiferirFb54 && RetardoPieza && RetardoCancion && tipo == 0xE && dOn > 0) DiferirFb54Tick = true;   // 00082 p5
            if (OcupPistas && tipo == 0xE && dOn > 0) FinRetardo0381 = Math.Max(FinRetardo0381, M.TiempoUs + UsOcupPista);   // 00086 p3
            DiagFb3e?.WriteLine($"F {M.TiempoUs} {tipo:X2} pistas {dPista} eventos {dEvento} voznota {dVozNota} on {dOn} off {dOff} ctx {dCtx} fin {dFin}");
        }
        if (M.TiempoUs < FinRetardo0381) return;                    // 00081 p6: FB3E retiene la CPU tras 03 81
        if (DiferirFb54Tick) { DiferirFb54Tick = false; return; }  // 00082 p5: primer 0E de la pieza nueva, FB54/FB80 al tick siguiente
        M.Seccion = "FB54";
        TareaMotorCpu();                                            // tarea FB54 (prioridad siguiente a FB3E, 00008); 00066 P3
        M.Seccion = "FB6A";
        TareaFundidoCpu();                                             // tarea FB6A C16AA0: fundido 89 + volumen ESP (00032)
        // tarea FB80: trap #7 (C10C4E) no la duerme si D892 >= FB92 y el planificador C10AC4 la reanuda en el acto
        // (antes FB54 si esta lista) -> ranuras repetidas en el mismo tick hasta ponerse al dia (00010 paso 1).
        // 00051 paso 6: mientras FB28 cargue el ESP sin ceder por trap (cedio por presupuesto en EspW), FB80 no corre
        // (MAME ram_f301: D892-FB92 = 7, FB80 atrasada tras la carga; primer GPR 8E despues de C19D74). El tick sigue
        // bajando FB92 y FB80 se pone al dia al terminar la carga.
        if (CorrutinaEsp is { Activa: true } && EsperaEsp == 0) return;
        if (ConDeuda && DeudaFb54Us > 0) { DeudaFb54Us = Math.Max(0, DeudaFb54Us - UsTick); return; }   // 00078: tick perdido para FB80
        int maxFb80 = ConDeuda && DeudaTope ? 1 : M.TiempoUs < FinRetardo0381 + UsCola0381 ? (Ocupacion81 ? TopeFb80Ocupacion : TopeFb80Tras0381) : 0x4000;   // 00081 p6: cola lenta tras 03 81
        if (Fb80PonerDia) maxFb80 = Math.Min(maxFb80, TopeFb80);   // 00082 p8
        //          // 00078 paso 7 variante B: sin deuda se pone al dia; SN_DEUDA_TOPE=1 = tope 1/tick
        if (OcupNotas && NotasFb80 >= 1 && M.TiempoUs < FinNotaOn) { FinColaNotas = FinNotaOn + UsCola0381; return; }   // 00087 p3: FB80 retenida
        if (OcupNotas && NotasFb80 >= 2 && M.TiempoUs < FinColaNotas) maxFb80 = Math.Min(maxFb80, TopeFb80Ocupacion);
        M.Seccion = "FB80";
        // 00105 p4: dominio musica (tras un 03 81: UsPresupuestoCarga >= 0): una ranura de FB80 solo se inicia si queda presupuesto en el tick;
        // si no, FB80 se atrasa (D894 crece) y la ROM entra en C18A2E/C18A5C cuando D894 > D898 (0x50).
        if (CpuCiclos.Presupuesto) { CpuCiclos.Trap(M, 7); CpuCiclos.Cambio(M); }   // 00103 p11: FB80 revisa y cede cada tick que llega aqui (trap #7 C10C4E + cambio de $134)
        for (int n = 0; (!ModeloCpu || CpuUs > 0) && (!CpuCiclos.Presupuesto || UsPresupuestoCarga < 0 || CpuCiclos.CiclosTickActual < CpuCiclos.CiclosTick) && n < maxFb80 && TareaEnvolventes() && ListaFB80(); n++) { M.Seccion = "FB54b"; TareaMotorCpu(); M.Seccion = "FB80"; }   // 00057/00066 P6: FB80 cede al agotar CpuUs
    }

    // ---------------- parser de comandos ----------------

    /// <summary>C12EA8: mensaje tipo 1 (paquete DPRAM). A5 = mensaje; (4,A5) = offset*2 del byte de largo.</summary>
    void Sub_C12EA8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12EA8); /* CIC00092 */
        A0 = 0x140000;
        D1 = SetW(D1, M.R16(A5 + 4));
        if ((short)Wd(D1) < 0) throw new NoTraducido(0xC0B3EC, "reinicio de protocolo (flag 0x910)");
        Sub_C12ECC();
    }

    /// <summary>C12ECC: valida [len][cmd] contra la tabla de largos C13260 y despacha por la tabla de saltos C1323E.
    /// Tambien usable directamente por las pruebas (A0 = 0x140000, D1 = offset*2 del largo, A5 = mensaje).</summary>
    public void Sub_C12ECC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12ECC); /* CIC00092 */
        D2 = SetB(D2, M.R8(A0 + Sx16(D1)));
        uint a5 = A5;                                               // move.w A5,-(A7)
        Sub_C12F08();
        bool bit7 = (D0 & 0x80) != 0;
        D0 &= ~0x80u;
        if (bit7 && Wd(D0) < 0x11 && (byte)D2 == M.R8(0xC13260 + Wd(D0)))
        {
            uint dest = 0xC10000u + M.R16(0xC1323E + 2 * Wd(D0));   // C12EF4..C12EFE
            Eventos.Add(new Evento("despacho", 0x80 + Wd(D0), dest, Paquete(Wd(D1) - 2 & 0x7FE)));
            if (Retardo0381 && Wd(D0) == 1) { FinRetardo0381 = M.TiempoUs + UsRetardo0381; if (DbgR0381) Console.Error.WriteLine($"R0381 set {M.TiempoUs}"); }   // 00081 p6
            bool es81 = Wd(D0) == 1;
            byte cancion81 = M.Dpram[((Wd(D1) - 2 + 4) & 0x7FE) >> 1];
            if (es81 && DbgR0381) Console.Error.WriteLine($"C81 {Paquete(Wd(D1) - 2 & 0x7FE)}");
            long nl0 = M.NLect, t81 = M.TiempoUs, c81 = CpuCiclos.CiclosTickActual;
            try { Despachar(dest); }
            catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0x80 + Wd(D0), e.Message)); }
            if (es81) { Lect81 = M.NLect - nl0; RetardoCancion = RetardoPiezaTodas || (RetardoPorLista ? CancionRetardo6ms(cancion81) : Lect81 < UmbralLect81);
                if (DbgR0381) Console.Error.WriteLine($"L81 {Lect81} cancion {cancion81:X2} retardo {RetardoCancion}"); }   // 00085 p4
            if (es81 && Ocupacion81) FinRetardo0381 = t81 + UsOcupBase + (long)(UsOcupPorLect * Lect81);   // 00086 p2
            if (CpuCiclos.Presupuesto && es81)   // 00104 p9: FB3E retiene la CPU lo que dura la carga en ciclos, a ritmo de CiclosDisponiblesCarga por tick
            {
                UsPresupuestoCarga = (CpuCiclos.CiclosTickActual - c81) * UsTick / CpuCiclos.CiclosDisponiblesCarga;
                FinRetardo0381 = Math.Max(FinRetardo0381, t81 + UsPresupuestoCarga);
                if (DbgR0381) Console.Error.WriteLine($"P81 ciclos {CpuCiclos.CiclosTickActual - c81} us {UsPresupuestoCarga}");
            }
            if (RetardoPieza && es81 && (RetardoCancion || CpuCiclos.Presupuesto)) MarcarPiezasNuevas();   // 00082 p4; 00085 p2: solo grupo 6,36 ms
        }
        else Eventos.Add(new Evento("rechazo", D0 & 0xFF, D2 & 0xFF, ""));
        A5 = Sx16(a5);                                              // movea.w (A7)+,A5
        if (LiberarMensaje) Trap4();                                // C12F04 trap #4
    }

    /// <summary>C12F08: siguiente byte del ring (D1 += 2 con vuelta en 0x800); D0 = byte (moveq #0 + move.b).</summary>
    void Sub_C12F08()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12F08); /* CIC00092 */
        D1 = SetW(D1, D1 + 2);
        if (Wd(D1) >= 0x800) D1 = SetW(D1, 0);
        D0 = M.R8(A0 + Sx16(D1));
    }

    /// <summary>C0B442: siguiente byte del ring del buzon; codigo identico a C12F08.</summary>
    void Sub_C0B442() => Sub_C12F08();

    /// <summary>C0B408: tarea creada por el lector de buzon C11100 (trap 9). D2 = offset del byte len.
    /// Valida [len][tipo]: tipo con bit5, (tipo&amp;~0x20) &lt; 2 y len == clave C0B4A2; despacha por tabla C0B49A.</summary>
    public void Sub_C0B408()
    {
        A0 = 0x140000;
        D1 = SetW(D1, D2);
        if ((short)Wd(D1) < 0) return;                              // C0B410 bpl / rts
        D2 = SetB(D2, M.R8(A0 + Sx16(D1)));
        Sub_C0B442();
        bool bit5 = (D0 & 0x20) != 0;
        D0 &= ~0x20u;
        if (!bit5 || Wd(D0) >= 2 || (byte)D2 != M.R8(0xC0B4A2 + Wd(D0))) return;
        uint dest = M.R32(0xC0B49A + 4 * Wd(D0));
        Eventos.Add(new Evento("despacho", 0x20 + Wd(D0), dest, ""));
        switch (dest)
        {
            case 0xC0B454: Sub_C0B454(); break;
            case 0xC0B47E: Sub_C0B47E(); break;
            default: throw new NoTraducido(dest, "destino C0B49A desconocido");
        }
    }

    /// <summary>C0B454 (cmd 0x23): D0 = preset; si &lt; 0x0D: C85E = (C85E &amp; E0) | D0, $D792 = FF, C0F440, D0 = 1, jmp C0F430.</summary>
    void Sub_C0B454()
    {
        Sub_C0B442();
        if ((byte)D0 >= 0x0D) return;                               // C0B45A bcc rts
        A0 = 0xFFFFC84A;
        WB(0xC85E, (RB(0xC85E) & 0xE0) | (byte)D0);
        WB(0xD792, 0xFF);
        Sub_C0F440();
        D0 = 1;
        Sub_C0F430();
    }

    /// <summary>C0B47E (cmd 0x24): D2 = 2*byte; (C84A + D2) = byte siguiente; C0F440; jmp C0F57A.</summary>
    void Sub_C0B47E()
    {
        Sub_C0B442();
        D2 = SetW(D2, Wd(D0) << 1);
        A1 = 0xFFFFC84A;
        Sub_C0B442();
        M.W8(A1 + Sx16(D2), (byte)D0);
        Sub_C0F440();
        Sub_C0F57A();
    }

    /// <summary>C0F430: trap #3 (nodo A5), (2,A5) = D0.w, trap #9 a la cola FB28 (tarea C0F4BC).</summary>
    void Sub_C0F430()
    {
        uint v = Wd(D0);
        Trap3();
        M.W16(A5 + 2, (ushort)v);
        A1 = 0xFFFFFB28;
        Trap9();
    }

    /// <summary>C0F440: A2 = C84A, D0 = C85E &amp; 1F (C0F474). Si D0 != $D790: preset &gt;= 0x0D -> D0 = 0, C85E &amp;= E0,
    /// $D792 = FF. A4 = C1C2D2 + 16*D0, D1 = D0 (C0F482). Devuelve C (C0D366) solo si D0 == $D790, ($CF82 == 0 o $D794 != 0)
    /// y $D8D2 != 0 (preset ya cargado).</summary>
    bool Sub_C0F440()
    {
        A2 = 0xFFFFC84A;
        D0 = SetW(D0, RB(0xC85E) & 0x1Fu);
        bool carry = false;
        if ((byte)D0 != RB(0xD790))
        {
            if ((byte)D0 >= 0x0D)
            {
                D0 = 0;
                WB(0xC85E, RB(0xC85E) & 0xE0);
                WB(0xD792, 0xFF);
            }
        }
        else if ((RB(0xCF82) == 0 || RW(0xD794) != 0) && RL(0xD8D2) != 0) carry = true;
        D1 = SetW(D1, D0);
        D0 = SetW(D0, Wd(D0) * 0x10u);                              // mulu.w: resultado 32 bits, D0 alto = 0
        D0 &= 0xFFFF;
        A4 = 0xC1C2D2 + Wd(D0);
        return carry;
    }

    /// <summary>Destinos de la tabla C1323E (leidos de la ROM en tiempo de ejecucion; aqui el codigo traducido de cada uno).</summary>
    void Despachar(uint dest)
    {
        switch (dest)
        {
            case 0xC12F20: Cmd80_C12F20(); break;
            case 0xC12F26: Cmd81_C12F26(); break;
            case 0xC12F1A: Cmd82_C12F1A(); break;
            case 0xC12F2C: Cmd83_C12F2C(); break;
            case 0xC12F42: Cmd84_C12F42(); break;
            case 0xC1301A: Cmd85_C1301A(); break;
            case 0xC12F62: Cmd86_C12F62(); break;
            case 0xC12F96: Cmd87_C12F96(); break;
            case 0xC12F7A: Cmd88_C12F7A(); break;
            case 0xC12FCC: Cmd89_C12FCC(); break;
            case 0xC130C6: Cmd8A_C130C6(); break;
            case 0xC130BA: Cmd8B_C130BA(); break;
            case 0xC130D2: Cmd8C_C130D2(); break;
            case 0xC130DA: Cmd8D_C130DA(); break;
            case 0xC130EA: Cmd8E_C130EA(); break;
            case 0xC1313C: Cmd8F_C1313C(); break;
            case 0xC13146: Cmd90_C13146(); break;
            default: throw new NoTraducido(dest, "destino de tabla de saltos desconocido");
        }
    }

    // ---------------- acceso de pruebas ----------------

    /// <summary>Solo pruebas: false = el parser no ejecuta el trap #4 final (los volcados "post" de MAME son previos a el).</summary>
    public bool LiberarMensaje = true;

    /// <summary>Solo pruebas (00008): se invoca al entrar en rutinas del motor de voz (C16F86, C192EE, C1971A, C17A88, C17028)
    /// con la direccion; <see cref="Registros"/> da D0..D7, A0..A6 en ese momento.</summary>
    public Action<uint>? Gancho;
    /// <summary>Solo pruebas (00046 paso 5): entra en C0B408 con D2 = offset del byte len en el ring DPRAM.</summary>
    public void ComandoBuzon(uint off) { D2 = off; Sub_C0B408(); }
    public uint[] Registros() =>new[] { D0, D1, D2, D3, D4, D5, D6, D7, A0, A1, A2, A3, A4, A5, A6 };

    /// <summary>Fija los registros usados por la entrada de pruebas del parser.</summary>
    public void PrepararParser(uint d1, uint a5) { A0 = 0x140000; D1 = d1; A5 = a5; }
}

/// <summary>MOVEP: acceso a bytes alternos (perifericos de 8 bits en direcciones pares, como la DPRAM).</summary>
public static class BusMovep
{
    public static ushort R16Movep(this Bus m, uint a) => (ushort)(m.R8(a) << 8 | m.R8(a + 2));
    public static uint R32Movep(this Bus m, uint a) => (uint)(m.R8(a) << 24 | m.R8(a + 2) << 16 | m.R8(a + 4) << 8 | m.R8(a + 6));
    public static void W16Movep(this Bus m, uint a, uint v) { m.W8(a, (byte)(v >> 8)); m.W8(a + 2, (byte)v); }
}

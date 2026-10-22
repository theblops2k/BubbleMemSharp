namespace BubbleMemories.Port;

/// <summary>
/// Cadena de sprites: de los objetos del juego a la RAM de sprites del hardware (0x600000, dos bancos que se alternan cada frame).
/// Capas (trap A023, 8 de 16 bytes en 0x400764): +0 bit 7 activa, +1 tipo (!= 0: ordenar por prioridad), W(+2) tamano del objeto,
/// W(+4) cantidad - 1, W(+6) orden, L(+8) base del pool. Cada frame sprite_layers_build (0x105BCC) junta los objetos activos y visibles
/// (B(obj) &amp; 0x84 == 0x84) y sprite_list_emit (0x105C54) escribe sus piezas. Entrada de sprite (16 bytes): W tile, W zoom,
/// W X | 0x5000, W Y, W atributo (codigo &lt;&lt; 8 | color); en un bloque de varias piezas solo la primera lleva posicion y las demas un
/// codigo de continuacion de la tabla 0x106508.
/// PENDIENTE: espejos de bloques (0x105DEA, 0x105E56, 0x105EC0), objetos 3D (0xA682A), visor de depuracion (0x1062A8).
/// </summary>
public sealed class Sprites
{
    readonly Mem m;
    public Sprites(Mem mem) { m = mem; }
    /// <summary>Port: cambia el compuesto (W cuenta - 1 + celdas de 10 bytes) que se va a dibujar. null = el del original.</summary>
    public Func<uint, uint>? Compuesto;
    /// <summary>Port (solo dibujo interpolado, Fps &gt; 60): por banco (0 / 1) y entrada de 16 bytes, el objeto que la emitio (a2; 0 = sin dueno:
    /// cabecera, restos) y el numero de entrada dentro del objeto. Fuera de la RAM del juego: no cambia la RAM ni el orden de dibujo.</summary>
    public readonly uint[][] Dueno = { new uint[0x800], new uint[0x800] };
    public readonly ushort[][] Pieza = { new ushort[0x800], new ushort[0x800] };
    /// <summary>Port: origen del objeto (W(a2 + 6), W(a2 + 0x0A)) al emitir la entrada; sirve para interpolar si cambia el tile.</summary>
    public readonly ushort[][] OrgX = { new ushort[0x800], new ushort[0x800] }, OrgY = { new ushort[0x800], new ushort[0x800] };
    /// <summary>Toque port (FourPlayers=T): por banco y entrada, jugador (1..4) de cuyo panel de items es la entrada (0 = ninguno); Video lo tine y le pone borde.</summary>
    public readonly byte[][] Panel = { new byte[0x800], new byte[0x800] };
    /// <summary>Toque port: (celda, dx, dy) de una pieza del compuesto 0x40EA4E -> jugador 1..4 si es un panel de items, 0 si no (Game.PanelJugadorDe).</summary>
    public Func<uint, short, short, int>? PanelDe;
    int pjAct;
    void Anotar(uint ent, uint obj, ref int pieza)
    {
        uint i = (ent & 0x7FFF) >> 4, b = (ent >> 15) & 1;
        if ((ent & 0xFF0000) != 0x600000) return;
        Panel[b][i] = (byte)pjAct;
        Dueno[b][i] = obj; Pieza[b][i] = (ushort)pieza++; OrgX[b][i] = m.W(obj + 6); OrgY[b][i] = m.W(obj + 0x0A);
    }

    /// <summary>0x10612E (reset): limpia la RAM de sprites y arma las cabeceras de los dos bancos.</summary>
    public void RamInit()
    {
        for (uint a = 0x600000; a < 0x610000; a += 4) m.L(a, 0);
        uint t = m.W(0x400000) != 0 ? 0x106206u : 0x1061D6u;                       // 0x10619A: 3 primeras entradas
        for (uint i = 0; i < 12; i++) { m.L(0x600000 + 4 * i, m.L(t + 4 * i)); m.L(0x608000 + 4 * i, m.L(t + 4 * i)); }
        m.W(0x401038, (ushort)(m.W(0x400000) != 0 ? 0x2000 : 0));                   // 0x1061C0
        for (uint i = 0; i < 46; i++)                                               // 0x10616C: 46 entradas con la plantilla de la ROM
            for (uint b = 0; b < 16; b++) { byte v = m.B(0x106236 + b); m.B(0x600030 + 16 * i + b, v); m.B(0x608030 + 16 * i + b, v); }
        m.W(0x60002A, m.W(0x401038)); m.W(0x60802A, m.W(0x401038));
        m.L(0x401030, 0x603420); m.L(0x401034, 0x60B420);
    }

    /// <summary>A023 (0x1063D0): agrega una capa y deja las activas compactadas y ordenadas por "orden". Devuelve su direccion o 0.
    /// (Sin modelar: los dos bloques de memoria dinamica que usa para ordenar.)</summary>
    public uint LayerAdd(int tipo, int orden, int tam, int cantidad, uint basePool)
    {
        if (cantidad < 1 || tam < 0x20) return 0;
        uint c = 0x400754; int k;
        for (k = 7; ; k--) { c += 16; if ((m.B(c) & 0x80) == 0) break; if (k == 0) return 0; }
        m.B(c, 0x80); m.B(c + 1, (byte)tipo); m.W(c + 6, (ushort)orden); m.W(c + 2, (ushort)tam); m.W(c + 4, (ushort)(cantidad - 1)); m.L(c + 8, basePool);
        m.W(c + 0x0C, 0x5555);
        var activas = new List<byte[]>();
        for (uint i = 0; i < 8; i++) if ((m.B(0x400764 + 16 * i) & 0x80) != 0) activas.Add(m.Dump(0x400764 + 16 * i, 16));
        var orden2 = activas.Select((b, i) => (b, i)).OrderBy(x => (short)(x.b[6] << 8 | x.b[7])).ThenBy(x => x.i).Select(x => x.b).ToList();
        for (int i = 0; i < orden2.Count; i++) for (uint b = 0; b < 16; b++) m.B(0x400764 + 16 * (uint)i + b, orden2[i][b]);
        for (c = 0x400754, k = 7; ; k--) { c += 16; if (m.W(c + 0x0C) == 0x5555 || k == 0) break; }
        m.W(c + 0x0C, 0);
        return c;
    }

    /// <summary>0x105BCC: una vez por frame, despues de las tareas.</summary>
    public void Build()
    {
        // 0x10609A: cambia de banco
        m.B(0x40103B, (byte)(m.B(0x40103B) ^ 1));
        m.L(0x40102C, m.L(0x106116 + 4u * m.W(0x40103A)) + 6);
        m.W(0x40101E, 0x312);
        Array.Clear(Panel[((m.L(0x40102C) - 0x16) >> 15) & 1]);
        Array.Clear(Dueno[((m.L(0x40102C) - 0x16) >> 15) & 1]);            // (primera entrada que se escribe: L - 16 - 6)                                    // port: duenos del banco que se rearma
        uint c = 0x400754, lista = 0x4007EC; int k = 8; bool vacia = true;
        for (; ; )
        {
            if (vacia) { m.W(0x40101C, 0); lista = 0x4007EC; vacia = false; }
            c += 16; if (--k < 0) break;
            if ((m.B(c) & 0x80) == 0) { vacia = true; continue; }
            m.L(0x401020, m.L(c + 8)); m.W(0x401024, m.W(c + 2)); m.W(0x401026, m.W(c + 4)); m.B(0x401028, m.B(c + 1));
            // 0x105F20: objetos activos y visibles a la lista (desplazamiento desde A5, prioridad)
            uint o = m.L(0x401020); int n = 0;
            for (int q = m.W(0x401026); q >= 0; q--, o += m.W(0x401024))
                if ((m.B(o) & 0x84) == 0x84) { m.W(lista, (ushort)(o - 0x408000)); m.W(lista + 2, m.W(o + 0x12)); lista += 4; n++; }
            m.W(0x40101C, (ushort)(m.W(0x40101C) + n));
            if (k != 0 && (m.B(c + 0x10) & 0x80) != 0 && m.W(c + 6) == m.W(c + 0x16)) continue;   // la capa siguiente comparte orden: se emiten juntas
            Emit();
            vacia = true;
        }
        // 0x1060BA: borra lo que sobra del frame anterior de este banco y escribe el control
        uint a0 = m.L(0x40102C) - 6; m.W(a0 - 8, 0);
        uint b = m.W(0x40103A);
        uint viejo = m.L(0x401030 + 4 * b); m.L(0x401030 + 4 * b, a0);
        if (viejo != 0 && (int)viejo < (int)a0)
            for (int n = (int)(a0 - viejo) >> 4; n >= 0; n--) { a0 -= 16; m.W(a0, 0); }
        m.W(0x401038, (ushort)(m.W(0x400000) != 0 ? 0x2000 : 0));
        ushort v = (ushort)(m.W(0x401038) | m.W(m.L(0x10611E + 4 * b) + 2));
        m.W(0x60002A, v); m.W(0x60802A, v);
    }

    // ---- 0x105F54: quicksort de longs [ini, fin) por la palabra baja (prioridad, con signo), de menor a mayor. Particion de Hoare con
    //      pivote al medio; tramos de menos de 15 (0x3C bytes) por insercion desde el final. No estable: el orden de prioridades iguales
    //      sale del algoritmo (antes el port usaba un orden estable; difiere con 15 o mas objetos, ej. introduccion 0xA78CA)
    void Quicksort(uint a0, uint a3)
    {
        var pila = new Stack<uint>(); pila.Push(0);
        for (; ; )
        {
            if (a3 - a0 >= 0x3C)                                                   // 0x105F70
            {
                uint a4 = a0 + (((a3 - a0) >> 1) & 0xFFFFFFFC);
                uint piv = m.L(a4); short p = (short)piv;
                uint a1 = a0, a2 = a3;
                for (; ; )
                {
                    uint d5;
                    do { d5 = m.L(a1); a1 += 4; } while (p > (short)d5);                  // 0x105F8E
                    do { a2 -= 4; d5 = m.L(a2); } while (p < (short)d5);                  // 0x105F94
                    if (a2 < a1) break;
                    a1 -= 4; uint d1 = m.L(a1); m.L(a1, m.L(a2)); a1 += 4; m.L(a2, d1);   // 0x105F88
                }
                a1 -= 4;
                if (a1 < a4) { pila.Push(a3); pila.Push(a1); a3 = a1; }                 // 0x105FA4: queda [a1, a3)
                else { pila.Push(a1); pila.Push(a0); a0 = a1; }                         // 0x105FAC: queda [a0, a1)
                continue;
            }
            uint b2 = a3 - 4, b1;                                                  // 0x105FB4: insercion
            for (; ; )
            {
                b1 = b2; b2 -= 4; uint d0 = m.L(b2);                                 // 0x105FCE
                if (b2 < a0) break;
                for (; ; )
                {
                    uint d1 = m.L(b1); b1 += 4;                                        // 0x105FBA
                    if ((short)d0 <= (short)d1) break;
                    m.L(b1 - 8, d1);
                    if (b1 >= a3) { b1 += 4; break; }
                }
                m.L(b1 - 8, d0);                                                       // 0x105FCA
            }
            uint s = pila.Pop(); if (s == 0) return;                                   // 0x105FD6
            a0 = s; a3 = pila.Pop();
        }
    }

    // ---- 0x105C54
    void Emit()
    {
        int cuenta = m.W(0x40101C);
        if (m.B(0x401028) != 0 && cuenta != 0)                                   // 0x105F02: por prioridad, de menor a mayor
        {
            m.L(0x4007E8, 0);
            Quicksort(0x4007EC, 0x4007EC + 4u * (uint)cuenta);
        }
        uint a3 = 0x4007EC;
        for (; ; )
        {
            m.W(0x40101C, (ushort)(m.W(0x40101C) - 1));
            if ((short)m.W(0x40101C) < 0) return;
            uint a2 = (uint)(0x408000 + (short)(m.L(a3) >> 16)); a3 += 4;
            m.L(0x40103C, a2); ushort num = m.W(a2 + 4); m.W(0x401040, num);
            uint a4 = m.L(m.L(0x105C44 + 4u * (uint)(num >> 13)) + 4u * (uint)(num & 0x1FFF));
            uint a4o = a4;                                 // port: compuesto del original (panel de items = 0x40EA4E)
            if (Compuesto != null) a4 = Compuesto(a4);   // port (4 jugadores): HUD de puntajes reubicado (Game.Hud4); con 2 jugadores devuelve a4
            if ((m.B(a2) & 0x20) != 0)                     // 0xA682A: objeto 3D: (L(+0x14), L(+0x18), W(+0x1C)) vistos desde L(0x40B070 / 74), W(0x40B078)
            {
                m.B(a2 + 1, (byte)(m.B(a2 + 1) | 0x80));
                int d0 = (ushort)(m.W(0x40B078) - m.W(a2 + 0x1C));
                if ((short)d0 >= 0)
                {
                    if ((m.B(a2) & 0x40) == 0) { byte z = (byte)(d0 >> 7); m.B(a2 + 0x11, z); m.B(a2 + 0x10, z); }
                    m.W(a2 + 0x12, (ushort)((((short)m.W(0x40B082) * (short)d0) << 1 >> 16) + m.W(0x40B080)));
                    d0++;
                    int x = unchecked(((int)(m.L(a2 + 0x14) - m.L(0x40B070)) / d0) * 0x140 + 0xA00000);
                    m.L(a2 + 6, (uint)x);
                    if (x >= 0 && x < 0x1400000)
                    {
                        int y = unchecked(((int)(m.L(a2 + 0x18) - m.L(0x40B074)) / d0) * 0x140 + 0x700000);
                        m.L(a2 + 0x0A, (uint)y);
                        if (y >= 0 && y < 0xE00000) m.B(a2 + 1, (byte)(m.B(a2 + 1) & ~0x80));
                    }
                }
            }
            int piezas = m.W(a4); a4 += 2; bool primera = true; int nPieza = 0;   // nPieza: port (Dueno / Pieza)
            for (; piezas >= 0; piezas--)
            {
                uint a1 = m.L(a4); short dx = (short)m.W(a4 + 4), dy = (short)m.W(a4 + 6); ushort d5 = m.W(a4 + 8); a4 += 10;
                pjAct = (a4o == 0x40EA4E && PanelDe != null) ? PanelDe(a1, dx, dy) : 0;   // port: panel de items de P1..P4 (tinte y borde en Video)
                byte col = m.B(a2 + 0x0E);
                if (col != 0) d5 = (ushort)((d5 & 0xFF00) | (primera ? col : (byte)(d5 + col)));
                primera = false;
                byte d6 = m.B(a2);
                if ((d6 & 2) != 0) { dx = (short)-dx; d5 ^= 0x200; }
                if ((d6 & 1) != 0) { dy = (short)-dy; d5 ^= 0x100; dy -= (short)m.W(a1 + 4); }
                dx += (short)m.W(a1 + 2); dy += (short)m.W(a1 + 4);
                ushort zoom = m.W(a2 + 0x10);
                if ((d6 & 8) != 0)
                {
                    if ((byte)zoom != 0) dx = (short)((dx * (byte)-(byte)zoom) >> 8);
                    if ((zoom >> 8) != 0) dy = (short)((dy * (byte)-(byte)(zoom >> 8)) >> 8);
                }
                int x = (ushort)(dx + (short)m.W(a2 + 6)) & 0xFFF, y = (ushort)(dy + (short)m.W(a2 + 0x0A)) & 0xFFF;
                int extra = m.W(a1 + 6);
                if (extra == 0)                                                    // 0x105D68: sprite de una pieza
                {
                    m.W(0x40101E, (ushort)(m.W(0x40101E) - 1)); if ((short)m.W(0x40101E) < 0) return;
                    uint a0 = m.L(0x40102C) - 16; m.L(0x40102C, a0);
                    m.W(a0, (ushort)y); m.W(a0 - 2, (ushort)(x + 0x5000)); m.W(a0 - 4, zoom);
                    m.W(a0 + 2, (ushort)((m.W(0x105DB2 + 2u * (uint)((d5 >> 8) & 3)) & 0xFF00) | (byte)d5));
                    m.W(a0 - 6, m.W(a1 + 8));
                    Anotar(a0 - 6, a2, ref nPieza);
                    continue;
                }
                {                                                                  // 0x105D0C: bloque de extra + 1 piezas
                    int cant = extra + 1;
                    m.W(0x40101E, (ushort)(m.W(0x40101E) - cant)); if ((short)m.W(0x40101E) < 0) return;
                    uint a0 = m.L(0x40102C) - 16u * (uint)cant; m.L(0x40102C, a0);
                    m.W(a0 - 4, zoom); m.W(a0, (ushort)y); m.W(a0 - 2, (ushort)(x | 0x5000));
                    for (int q = 0; q < cant; q++) Anotar(a0 - 6 + 16u * (uint)q, a2, ref nPieza);   // port: entradas del bloque, en orden
                    int filas = (sbyte)m.B(a1), cols = (sbyte)m.B(a1 + 1);
                    uint a6 = m.L((uint)(0x106508 + (filas << 7) + 4 * cols));       // codigos de continuacion [filas - 1][columnas - 1]
                    uint t = a1 + 8;                                               // tiles: W(cuadro + 8), ... (por columnas, filas + 1 cada una)
                    int espejos = (d5 >> 8) & 3;                                   // bit 0 espejo Y (bit 8 del atributo), bit 1 espejo X (bit 9)
                    void Cont(ushort tile, int bits) { m.W(a0 - 6, tile); m.W(a0, 0); m.W(a0 + 2, (ushort)(m.W(a6) | bits)); a6++; a0 += 16; }
                    if (espejos == 0)                                              // 0x105DBA
                    {
                        m.W(a0 + 2, (ushort)(m.B(a6) << 8 | (byte)d5)); a6++;
                        m.W(a0 - 6, m.W(t)); t += 2; a0 += 16;
                        for (int i = 0; i < extra; i++, t += 2) Cont(m.W(t), 0);
                    }
                    else if (espejos == 2)                                         // 0x105DEA: espejo X: columnas de la ultima a la primera
                    {
                        m.W(a0 + 2, (ushort)((m.B(a6) << 8 | (byte)d5) | 0x100)); a6++;
                        t += 2u * (uint)(extra - filas); uint dCol = 4u * (uint)(filas + 1);
                        m.W(a0 - 6, m.W(t)); t += 2; a0 += 16;
                        for (int i = 0; i < filas; i++, t += 2) Cont(m.W(t), 0x100);
                        for (int c2 = cols - 1; c2 >= 0; c2--) { t -= dCol; for (int i = 0; i <= filas; i++, t += 2) Cont(m.W(t), 0x100); }
                    }
                    else if (espejos == 1)                                         // 0x105E56: espejo Y: cada columna de abajo hacia arriba
                    {
                        m.W(a0 + 2, (ushort)((m.B(a6) << 8 | (byte)d5) | 0x200)); a6++;
                        t += 2u * (uint)(filas + 1); uint dCol = 4u * (uint)(filas + 1);
                        t -= 2; m.W(a0 - 6, m.W(t)); a0 += 16;
                        for (int i = 0; i < filas; i++) { t -= 2; Cont(m.W(t), 0x200); }
                        for (int c2 = cols - 1; c2 >= 0; c2--) { t += dCol; for (int i = 0; i <= filas; i++) { t -= 2; Cont(m.W(t), 0x200); } }
                    }
                    else                                                           // 0x105EC0: los dos espejos: todos los tiles al reves
                    {
                        t += 2u * (uint)(extra + 1);
                        t -= 2; m.W(a0 - 6, m.W(t));
                        m.W(a0 + 2, (ushort)(((m.W(a6) | 0x300) & 0xFF00) | (byte)d5)); a6++; a0 += 16;
                        for (int i = 0; i < extra; i++) { t -= 2; Cont(m.W(t), 0x300); }
                    }
                }
            }
        }
    }
}

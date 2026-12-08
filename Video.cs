using System.IO.Compression;

namespace BubbleMemories.Port;

/// <summary>
/// Dibujo de la pantalla (320 x 224) a partir de la memoria de video emulada. Por ahora solo la capa de texto:
/// celdas de 2 bytes en 0x61C000 (64 x 64 de 8 x 8 px), celda = color &lt;&lt; 9 | espejo X &lt;&lt; 8 | caracter; dibujos de 4 bits por pixel en
/// 0x61E000 (32 bytes por caracter); colores 0x00RRGGBB en 0x440000 (16 por color de texto); pixel 0 = transparente.
/// PENDIENTE: capas de tiles, sprites, line RAM, prioridades.
/// </summary>
public sealed class Video
{
    public const int Ancho = 320, Alto = 224;
    readonly Mem m;
    public readonly uint[] Pantalla = new uint[Ancho * Alto];   // 0x00RRGGBB

    readonly byte[]? gfxSprites;                              // graficos de sprites (region "sprites" de MAME): 128 bytes por tile de 16 x 16, 4 bits por pixel

    readonly byte[]? gfxTiles, gfxAltos;

    public Video(Mem mem, byte[]? graficosDeSprites = null, byte[]? graficosDeTiles = null, byte[]? graficosAltos = null)
    { m = mem; gfxSprites = AgregarTilesCartelP34(graficosDeSprites); gfxTiles = graficosDeTiles; gfxAltos = graficosAltos; }

    /// <summary>Port 4 jugadores: tiles 0x8000 ("3") y 0x8001 ("4") = tile 0x10F de la ROM ("PU" arriba, "1" abajo) con el digito redibujado
    /// (relleno pen 1, contorno pen 7). Para el cartel "PUSH 3P / 4P TO CONTINUE" (la ROM solo tiene 1P / 2P). Los tiles de la ROM no cambian;
    /// se agrega al final de una copia del arreglo (la ROM llena 0x0000..0x7FFF).</summary>
    public const int TileCartel3 = 0x8000, TileCartel4 = 0x8001;
    static byte[]? AgregarTilesCartelP34(byte[]? g)
    {
        if (g == null || g.Length != 0x8000 * 128) return g;
        string[][] glifo = {
            new[] { "1111.", "....1", ".111.", "....1", "1111." },
            new[] { "...1.", "..11.", ".1.1.", "11111", "...1." } };
        var n = new byte[0x8002 * 128];
        Array.Copy(g, n, g.Length);
        for (int d = 0; d < 2; d++)
        {
            int o = (0x8000 + d) * 128;
            Array.Copy(g, 0x10F * 128, n, o, 128);
            void Pix(int x, int y, int v) { int i = o + 8 * y + (x >> 1); n[i] = (byte)((x & 1) == 0 ? (n[i] & 0xF0) | v : (n[i] & 0x0F) | (v << 4)); }
            for (int y = 8; y <= 14; y++) for (int x = 8; x <= 15; x++) Pix(x, y, 0);
            bool Rel(int x, int y) { int gx = x - 9, gy = y - 9; return gx >= 0 && gx < 5 && gy >= 0 && gy < 5 && glifo[d][gy][gx] == '1'; }
            for (int y = 8; y <= 14; y++) for (int x = 8; x <= 14; x++)
            {
                if (Rel(x, y)) { Pix(x, y, 1); continue; }
                bool borde = false;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (Rel(x + dx, y + dy)) borde = true;
                if (borde) Pix(x, y, 7);
            }
        }
        return n;
    }

    static readonly int[] OrdenTile = { 0, 2, 1, 3 };
    static readonly int FilaSigno = Environment.GetEnvironmentVariable("PORT_FILA_SIGNO") == "-1" ? -1 : 1;   // (para calibrar)
    static readonly int RecorteX = int.TryParse(Environment.GetEnvironmentVariable("PORT_RECORTE_X"), out int rx) ? rx : 0x30;   // (ajustable para calibrar)
    uint[] FondoModo = new uint[0];                        // color que habia debajo de la tanda de pixeles del modo actual
    byte[] PrioPixel = new byte[0];                        // prioridad (0..15) del pixel ya dibujado
    static readonly bool PrioridadActiva = Environment.GetEnvironmentVariable("PORT_SIN_PRIORIDAD") != "1";   // (para comparar)
    uint[] ColorCapa = new uint[0];                        // color crudo de la capa translucida (bit 31 = valido), para mezclar un sprite de debajo
    byte[] ModoFondo = new byte[0];                       // modo del pixel que quedo debajo de esa tanda
    byte[] ModoPixel = new byte[0];                        // modo de mezcla (0 opaco / fondo, 1 A, 2 B) del pixel de capa ya dibujado
    bool[] Modo3 = new bool[0];                            // pixel puesto por un sprite de modo 3 (no lo escala el brillo de 0x626200)
    static readonly int SoloCapa = int.TryParse(Environment.GetEnvironmentVariable("PORT_SOLO_CAPA"), out int sc) ? sc : -1;   // depuracion: dibuja una sola capa

    /// <summary>Capa de tiles 0x610000 (64 x 32 tiles de 16 x 16; palabra larga por tile: W atributo (bit 14 espejo X, bit 15 espejo Y,
    /// bits 8-0 color), W numero). Pen = color * 16 + pixel. PENDIENTE: scroll (0x660000), las otras 3 capas, line RAM, 2 bits altos.</summary>
    // Scroll: variables de RAM que 0x104A06 pasa a los registros 0x660000 (X de la capa k en L(0x40027C + 4k), Y en L(0x400290 + 4k), 16.16).
    // Se toma la parte entera; pantalla (x, y) = capa (x + X, y + Y) modulo 1024 x 512 (EV-320) [?] signo comprobado solo con Y.
    readonly uint[] palCapa = new uint[0x2100];            // paleta 0x440000 (0x00RRGGBB por pen), armada una vez por Dibujar()
    void ArmarPaletaCapa()
    {
        byte[] pp = m.Pagina(0x44);
        for (int i = 0; i < 0x2100; i++) { int o = 4 * i; palCapa[i] = (uint)(pp[o + 1] << 16 | pp[o + 2] << 8 | pp[o + 3]); }
    }

    void DibujarCapa(int k, int y, ushort reg)
    {
        // Mezcla (bit 14 = A, bit 15 = B) con W(0x62623E) (linea 0, se mantiene en las lineas sin habilitar) [?]: nibbles n3 n2 n1 n0;
        // A: capa * (15 - n2) / 8 + debajo * n3 / 8; B: capa * (15 - n0) / 8 + debajo * n1 / 8 (cada factor hasta 8) (EV-322) [?]
        int mezcla = (reg >> 14) & 3; ushort bv = Linea(0x626200, y);
        int fs = 8, fd = 0;
        if (mezcla == 1) { fs = Math.Min(8, 15 - ((bv >> 8) & 15)); fd = Math.Min(8, bv >> 12); }
        else if (mezcla == 2) { fs = Math.Min(8, 15 - (bv & 15)); fd = Math.Min(8, (bv >> 4) & 15); }
        if (gfxTiles == null) return;
        uint baseCapa = (uint)(0x610000 + 0x2000 * k);
        int sx = (short)m.W((uint)(0x40027C + 4 * k)), sy0 = (short)m.W((uint)(0x400290 + 4 * k));
        if (previo != null) { sx = Interp(previo.CapaX[k], sx, 1024, 64); sy0 = Interp(previo.CapaY[k], sy0, 512, 64); }   // Fps > 60 (solo copia)
        sx += FilaSigno * ((short)Linea((uint)(0x62A000 + 0x200 * k), y) >> 6);   // scroll por linea, en 1/64 de pixel (EV-358)
        {
            int ly = (y + sy0) & 511;
            // Planos de recorte (EV-358): bits 8-11 del registro de la capa = plano n activo; bits 4-7 = invertido. Plano n: W(0x625000 + 0x200 n) de la
            // linea = derecha << 8 | izquierda, con el bit 8 de cada uno en 0x624400 (planos 0 / 1: bits 13-12 / 15-14) o 0x624600 (planos 2 / 3);
            // coordenada = x de pantalla + RecorteX. Se ve donde izquierda < x < derecha.
            int nRec = 0; Span<int> recIzq = stackalloc int[4], recDer = stackalloc int[4]; Span<bool> recInv = stackalloc bool[4];
            for (int n = 0; n < 4; n++)
            {
                if ((reg & (0x100 << n)) == 0) continue;
                ushort w = Linea((uint)(0x625000 + 0x200 * n), y), alto = Linea((uint)(0x624400 + 0x200 * (n >> 1)), y);
                int sh = 12 + 2 * (n & 1);
                recIzq[nRec] = (w & 0xFF) | (((alto >> sh) & 1) << 8); recDer[nRec] = (w >> 8) | (((alto >> (sh + 1)) & 1) << 8);
                recInv[nRec] = (reg & (0x10 << n)) != 0; nRec++;
            }
            byte[] pg = m.Pagina(0x61); int ultCol = -1; ushort at = 0, t = 0;   // celda leida solo al cambiar lx >> 4
            for (int x = 0; x < Ancho; x++)
            {
                if (nRec != 0)
                {
                    bool fuera = false;
                    for (int n = 0; n < nRec; n++) { bool dentro = x + RecorteX > recIzq[n] && x + RecorteX < recDer[n]; if (dentro == recInv[n]) { fuera = true; break; } }
                    if (fuera) continue;
                }
                int lx = (x + sx) & 1023;
                int col16 = lx >> 4;
                if (col16 != ultCol)
                {
                    int e = (int)((baseCapa + (uint)((ly >> 4) * 256 + col16 * 4)) & 0xFFFF);
                    at = (ushort)(pg[e] << 8 | pg[e + 1]); t = (ushort)(pg[e + 2] << 8 | pg[e + 3]); ultCol = col16;
                }
                if (t == 0) continue;
                int col = at & 0x1FF;
                int gx = (at & 0x4000) != 0 ? 15 - (lx & 15) : lx & 15, gy = (at & 0x8000) != 0 ? 15 - (ly & 15) : ly & 15;
                int b = gfxTiles[t * 128 + 8 * gy + 4 * (gx >> 3) + OrdenTile[(gx >> 1) & 3]];
                int pix = (b >> (4 * (gx & 1))) & 15;
                int planos = (at >> 10) & 3;             // bits 10-11 del atributo: 0 = 4 bpp, 1 = 5 bpp, 3 = 6 bpp (EV-317)
                if (gfxAltos != null && planos != 0)
                {
                    uint h = (uint)(t * 64 + 4 * gy + 2 * (gx >> 3));
                    pix |= ((gfxAltos[h] >> (gx & 7)) & 1) << 4;
                    if (planos == 3) pix |= ((gfxAltos[h + 1] >> (gx & 7)) & 1) << 5;
                }
                if (pix == 0) continue;
                uint c = palCapa[col * 16 + pix];
                // Un pixel con mezcla A o B se mezcla contra lo que hay debajo de la tanda de pixeles de su mismo modo (FondoModo): dos capas del
                // mismo modo no se suman entre si, la de arriba reemplaza a la de abajo (EV-350, EV-351)
                int ix = y * Ancho + x;
                if (mezcla == 1 || mezcla == 2)
                {
                    if (ModoPixel[ix] != mezcla) { FondoModo[ix] = Pantalla[ix]; ModoFondo[ix] = ModoPixel[ix]; }
                    // la pareja de la mezcla es el pixel de debajo solo si es del otro modo (A contra B); si es opaco o no hay, es negro (EV-354)
                    // ronda 70 (MAME): el agua pf1 (mezcla B) se mezcla tambien con lo opaco de debajo (pf0), no con negro (corrige EV-354) [?]
                    ColorCapa[ix] = c | 0x80000000u;      // color crudo de la capa translucida: un sprite de menor prioridad se mezcla con el
                    if (fs != 8 || fd != 0) c = Mezclar(c, FondoModo[ix], fs, fd);
                }
                else ColorCapa[ix] = 0;
                Pantalla[ix] = c; ModoPixel[ix] = (byte)mezcla; PrioPixel[ix] = (byte)(reg & 15);
            }
        }
    }

    static int Pos12(ushort w) { int v = w & 0xFFF; return v >= 0x800 ? v - 0x1000 : v; }

    /// <summary>Sprites del banco recien armado (W(0x40103A)). Entrada: W tile, W zoom, W X, W Y, W (control &lt;&lt; 8 | color).
    /// Control: bit 0 espejo X, bit 1 espejo Y, bit 3 "sigue un bloque"; en las piezas de un bloque: bit 2 = mismo color y origen,
    /// bits 6 / 7 = X igual a la anterior / + 16, bits 4 / 5 = Y igual / + 16. Color: pen = 0x1000 + color * 16 + pixel (paleta 0x440000 + 4 * pen).
    /// Zoom: ver za / zb abajo (inferido). PENDIENTE: planos extra (5 / 6 bits), scroll global de sprites (se toma X / Y tal cual), prioridades contra las capas.</summary>
    // registrar != null (Capturar, Fps > 60): solo anota las posiciones de origen por entrada, sin dibujar.
    // Toque port (FourPlayers=T, Sprites.Panel): paneles de items P1 verde, P2 azul, P3 rosa, P4 amarillo (RGB fijos): tinte de ~15 % sobre el pixel
    // del panel y borde de 1 px (el contorno de los pixeles del panel visibles) del mismo color. Sin FourPlayers=T Sprites.Panel es todo 0.
    static readonly uint[] ColPanel = { 0, 0x30D040, 0x3070F0, 0xF060B0, 0xF0D020 };
    readonly List<(int X, int Y, int Pj)> pixPanel = new();
    static uint TintePanel(uint c, uint t)
    {
        uint r = 0;
        for (int sh = 0; sh < 24; sh += 8) r |= (uint)((((c >> sh) & 255) * 17 + ((t >> sh) & 255) * 3) / 20) << sh;
        return r;
    }

    void DibujarSprites(Instante? registrar = null)
    {
        if (gfxSprites == null) return;
        pixPanel.Clear();
        // El hardware muestra el banco armado en el frame ANTERIOR (doble buffer): no el ultimo que escribio sprite_layers_build (EV-314)
        uint banco = 0x600000 + 0x8000u * (uint)(m.W(0x40103A) ^ 1);
        int bb = (int)((banco >> 15) & 1);                    // banco 0 / 1 (Sprites.Dueno)
        int bx = 0, by = 0, ux = 0, uy = 0, ucolor = 0; bool bloque = false;
        // Zoom (W +2 de la primera entrada del bloque): byte bajo X, alto Y; tamano de pieza (0x100 - zoom) / 16 px, acumulado en 1/16 px
        // con redondeo (+8) para que las piezas de un bloque queden pegadas [?: inferido, comparado a ojo con capturas de MAME, intro 0xA78CA]
        int za = 0x100, zb = 0x100, fx = 0, fy = 0;
        // Scroll de sprites: la cabecera del banco trae una entrada 0xBxxx (aca 0xB02E, 0x001F = 46, 31) que fija el origen global; las
        // entradas con el bit 15 de X no lo suman. La zona visible empieza en (46, 32) (ajustado con la captura de MAME: EV-310).
        const int VisX = 46, VisY = 31;   // (EV-310: con 32 el cartel salia 1 px arriba)
        int gx0 = 0, gy0 = 0, sx0 = 0, sy0 = 0;
        int PosX(ushort w) => Pos12(w) + ((w & 0x8000) != 0 ? 0 : (w & 0x4000) != 0 ? gx0 : gx0 + sx0) - VisX;
        int PosY(ushort wx, ushort wy) => Pos12(wy) + ((wx & 0x8000) != 0 ? 0 : (wx & 0x4000) != 0 ? gy0 : gy0 + sy0) - VisY;
        for (uint e = banco; e < banco + 0x8000; e += 16)
        {
            ushort w0 = m.W(e), w2 = m.W(e + 4), w3 = m.W(e + 6), w4 = m.W(e + 8);
            if ((w3 & 0x8000) != 0) continue;                 // orden especial, no es un sprite
            if ((w2 & 0xF000) == 0xA000) { gx0 = Pos12(w2); gy0 = Pos12(w3); }
            if ((w2 & 0xF000) == 0x5000) { sx0 = Pos12(w2); sy0 = Pos12(w3); }
            if ((w2 & 0xF000) == 0xB000) { gx0 = sx0 = Pos12(w2); gy0 = sy0 = Pos12(w3); }
            int cont = w4 >> 8, color, x, y;
            if (registrar == null && previo == null)
            {
                if (bloque)
                {
                    color = (cont & 4) != 0 ? ucolor : w4 & 0xFF;
                    if ((cont & 0x40) == 0) { x = (cont & 4) != 0 ? bx : (bx = PosX(w2)); fx = 0; } else { x = ux; if ((cont & 0x80) != 0) fx += za; }
                    if ((cont & 0x10) == 0) { y = (cont & 4) != 0 ? by : (by = PosY(w2, w3)); fy = 0; } else { y = uy; if ((cont & 0x20) != 0) fy += zb; }
                }
                else
                {
                    color = w4 & 0xFF; x = bx = PosX(w2); y = by = PosY(w2, w3); fx = fy = 0;
                    ushort zoom = m.W(e + 2); za = 0x100 - (zoom & 0xFF); zb = 0x100 - (zoom >> 8);
                }
            }
            else
            {
                // Fps > 60: mismo calculo, pero los origenes nuevos (cabeza de bloque, o pieza sin "igual / +16" ni bit 2) se anotan (registrar)
                // o se interpolan con la entrada del mismo indice de la pasada anterior; las piezas encadenadas heredan (ux / uy, bx / by).
                int nx = 0, ny = 0, f = 0;
                x = y = 0;
                if (bloque)
                {
                    color = (cont & 4) != 0 ? ucolor : w4 & 0xFF;
                    if ((cont & 0x40) == 0) { if ((cont & 4) != 0) x = bx; else { nx = PosX(w2); f |= 1; } fx = 0; } else { x = ux; if ((cont & 0x80) != 0) fx += za; }
                    if ((cont & 0x10) == 0) { if ((cont & 4) != 0) y = by; else { ny = PosY(w2, w3); f |= 2; } fy = 0; } else { y = uy; if ((cont & 0x20) != 0) fy += zb; }
                }
                else
                {
                    color = w4 & 0xFF; nx = PosX(w2); ny = PosY(w2, w3); f = 3; fx = fy = 0;
                    ushort zoom = m.W(e + 2); za = 0x100 - (zoom & 0xFF); zb = 0x100 - (zoom >> 8);
                }
                if (f != 0)
                {
                    int i = (int)((e - banco) >> 4);
                    // Dueno de la entrada (Sprites.Emit): las prioridades iguales se reordenan cada pasada (quicksort no estable), el indice no
                    // sirve para emparejar; (dueno, pieza) si. Sin dueno (cabecera, Spr null): por indice, como antes.
                    uint own = Spr != null ? Spr.Dueno[bb][i] : 0;
                    ulong key = (ulong)own << 16 | (Spr != null ? Spr.Pieza[bb][i] : 0u);
                    if (registrar != null)
                    {
                        registrar.X[i] = nx; registrar.Y[i] = ny; registrar.F[i] = (byte)f; registrar.W0[i] = w0; registrar.W4[i] = w4;
                        if (own != 0) { registrar.OrgX[i] = Spr!.OrgX[bb][i]; registrar.OrgY[i] = Spr.OrgY[bb][i]; registrar.Mapa[key] = i; }
                    }
                    else
                    {
                        int j = i, r = 2;                    // r: 0 interpolada, 1 interpolada con cambio de tile, 2 sin pareja
                        // con dueno se tolera otro espejo / color (bits 0x03FF de W4): la burbuja alterna espejo X con el tile (EV pre-nivel 1)
                        if ((own == 0 || previo!.Mapa.TryGetValue(key, out j)) && previo!.F[j] == f
                            && (previo.W4[j] == w4 || (own != 0 && ((previo.W4[j] ^ w4) & 0xFC00) == 0)))
                        {
                            int px = previo.X[j], py = previo.Y[j];
                            // mismo dueno y pieza con otro tile o espejo (cambio de cuadro de animacion): la posicion anterior sale del movimiento
                            // del origen del objeto (12 bits, con vuelta), no de la pieza vieja, que puede tener otro desplazamiento
                            if (previo.W0[j] == w0 && previo.W4[j] == w4) r = 0;
                            else if (own != 0)
                            {
                                px = nx - ((Spr!.OrgX[bb][i] - previo.OrgX[j]) << 20 >> 20); py = ny - ((Spr.OrgY[bb][i] - previo.OrgY[j]) << 20 >> 20);
                                r = 1;
                            }
                            if (r < 2 && ((f & 1) == 0 || Math.Abs(nx - px) <= SaltoSprite) && ((f & 2) == 0 || Math.Abs(ny - py) <= SaltoSprite))
                            {
                                if ((f & 1) != 0) nx = Interp(px, nx, 0, SaltoSprite);
                                if ((f & 2) != 0) ny = Interp(py, ny, 0, SaltoSprite);
                            }
                            else r = 2;
                        }
                        if (w0 != 0)
                        {
                            Cuenta[own != 0 ? 1 : 0, r]++;
                            if (PorDueno != null && own != 0) { if (!PorDueno.TryGetValue(own, out var c3)) PorDueno[own] = c3 = new long[3]; c3[r]++; }
                        }
                    }
                    if ((f & 1) != 0) x = bx = nx;
                    if ((f & 2) != 0) y = by = ny;
                }
            }
            ucolor = color; ux = x; uy = y; bloque = (cont & 8) != 0;
            if (registrar != null) continue;
            if (w0 == 0) continue;
            bool ex = (cont & 1) != 0, ey = (cont & 2) != 0;
            int pjE = Spr != null ? Spr.Panel[bb][(int)((e - banco) >> 4)] : 0;   // jugador del panel de items (0 = no es panel)
            int t = w0 * 128;
            if (t + 128 > gfxSprites.Length) continue;
            int x0 = x + ((fx + 8) >> 4), y0 = y + ((fy + 8) >> 4);
            int ancho = x + ((fx + za + 8) >> 4) - x0, alto = y + ((fy + zb + 8) >> 4) - y0;
            for (int py = 0; py < alto; py++)
            {
                int sy = y0 + py; if (sy < 0 || sy >= Alto) continue;
                for (int px = 0; px < ancho; px++)
                {
                    int sx = x0 + px; bool fuera = sx < 0 || sx >= Ancho;
                    if (fuera && (RecorteIntroTaito || !SpritesLaterales || sx < -MargenLatAct || sx >= Ancho + MargenLatAct)) continue;
                    int qx = px * 16 / ancho, qy = py * 16 / alto;
                    int gx = ex ? 15 - qx : qx, gy = ey ? 15 - qy : qy;
                    int pix = (gfxSprites[t + 8 * gy + (gx >> 1)] >> (4 * (gx & 1))) & 15;
                    if (pix == 0) continue;
                    uint c = m.L((uint)(0x440000 + 4 * (0x1000 + color * 16 + pix))) & 0xFFFFFF;
                    if (pjE != 0) c = TintePanel(c, ColPanel[pjE]);
                    if (fuera)                                 // SpritesLaterales: opaco, sin prioridad (solo pantalla); burbujas de la intro (color 0x24) translucidas
                    {
                        int li = sx < 0 ? sy * MargenLatAct + sx + MargenLatAct : sy * MargenLatAct + sx - Ancho;
                        uint[] lat = sx < 0 ? LatIzq : LatDer; byte[] mz = sx < 0 ? MezIzq : MezDer;
                        int mdl = (Linea(0x626000, sy) >> (2 * (color >> 6))) & 3;
                        if (LateralesIntro && color == 0x24 && (mdl == 1 || mdl == 2))
                        {
                            // misma mezcla que dentro de la pantalla (modo 1 / 2, fs de 0x626200) sobre una capa opaca: fd = 8 - fs; destino = pixel lateral previo (personaje)
                            // o, si no hay, el fondo de la barra (lo mezcla Ventana.RellenoLateral con MezIzq / MezDer = fs + 1)
                            ushort bv2 = Linea(0x626200, sy);
                            int fs2 = mdl == 1 ? Math.Min(8, 15 - ((bv2 >> 8) & 15)) : Math.Min(8, 15 - (bv2 & 15));
                            if (lat[li] != 0 && mz[li] == 0) lat[li] = Mezclar(c, lat[li] & 0xFFFFFF, fs2, 8 - fs2) | 0xFF000000;
                            else { lat[li] = c | 0xFF000000; mz[li] = (byte)(fs2 + 1); }
                        }
                        else { lat[li] = c | 0xFF000000; mz[li] = 0; }
                        if (pjE != 0) pixPanel.Add((sx, sy, pjE));
                        continue;
                    }
                    // Mezcla de sprites: 2 bits por grupo (bits 7-6 del color) en el byte bajo de W(0x62603E) de la linea: 1 = A, 2 = B, 0 / 3 opaco;
                    // mismos factores (0x626200) y misma regla que las capas (EV-354) [?]
                    int ix = sy * Ancho + sx, modo = (Linea(0x626000, sy) >> (2 * (color >> 6))) & 3;
                    // Prioridad del grupo: nibble (color >> 6) de W(0x62763E) de la linea; no tapa a la capa o al pivote de prioridad mayor.
                    // Entre sprites manda el orden de la lista (PrioPixel guarda solo capas y pivote) (EV-358)
                    int prio = (Linea(0x627600, sy) >> (4 * (color >> 6))) & 15;
                    // Toque port (FourPlayers=T, destello de BossEnd, Game.BossEnd): P3 / P4 (bancos 0xF4 / 0xF7, grupo 3) comparan con la prioridad del grupo 2 (P1 / P2)
                    // para quedar tapados por el destello igual que ellos; solo la comparacion, no el color ni la mezcla
                    if (DestelloP34 && (color == 0xF4 || color == 0xF7)) prio = (Linea(0x627600, sy) >> 8) & 15;
                    if (PrioridadActiva && prio < PrioPixel[ix])
                    {
                        // debajo de una capa translucida (A/B) el sprite se ve mezclado con ella, con los fs/fd del modo de la capa (ronda 70, MAME) [?]
                        int mc = ModoPixel[ix];
                        if ((ColorCapa[ix] & 0x80000000u) != 0 && (mc == 1 || mc == 2))
                        {
                            ushort bc = Linea(0x626200, sy);
                            int fsc = mc == 1 ? Math.Min(8, 15 - ((bc >> 8) & 15)) : Math.Min(8, 15 - (bc & 15));
                            int fdc = mc == 1 ? Math.Min(8, bc >> 12) : Math.Min(8, (bc >> 4) & 15);
                            Pantalla[ix] = (fsc != 8 || fdc != 0) ? Mezclar(ColorCapa[ix] & 0xFFFFFF, c, fsc, fdc) : ColorCapa[ix] & 0xFFFFFF;
                        }
                        continue;
                    }
                    if (modo == 1 || modo == 2)
                    {
                        ushort bv = Linea(0x626200, sy);
                        int fs = modo == 1 ? Math.Min(8, 15 - ((bv >> 8) & 15)) : Math.Min(8, 15 - (bv & 15));
                        int fd = modo == 1 ? Math.Min(8, bv >> 12) : Math.Min(8, (bv >> 4) & 15);
                        if (ModoPixel[ix] != modo) { FondoModo[ix] = Pantalla[ix]; ModoFondo[ix] = ModoPixel[ix]; }
                        if (ModoFondo[ix] == 0 && PrioPixel[ix] != 0) c = Mezclar(c, FondoModo[ix], fs, 8 - fs);   // sobre una capa opaca: mezcla con ella, fd = 8 - fs (titulo frame 1414, EV-420) [?]
                        else if (fs != 8 || fd != 0) c = Mezclar(c, ModoFondo[ix] == 3 - modo ? FondoModo[ix] : 0u, fs, fd);
                    }
                    else if (modo == 3) { Pantalla[ix] = c; Modo3[ix] = true; ColorCapa[ix] = 0; if (pjE != 0) pixPanel.Add((sx, sy, pjE)); continue; }   // modo 3: opaco, pero no corta la tanda de mezcla de debajo (titulo frame 1414, EV-420) [?]
                    else modo = 0;
                    Pantalla[ix] = c; ModoPixel[ix] = (byte)modo; Modo3[ix] = false; ColorCapa[ix] = 0;
                    if (pjE != 0) pixPanel.Add((sx, sy, pjE));
                }
            }
        }
        if (pixPanel.Count > 0)                              // borde de 1 px de cada panel: pixeles visibles en el contorno de su caja
        {
            var mnx = new int[5]; var mxx = new int[5]; var mny = new int[5]; var mxy = new int[5];
            Array.Fill(mnx, int.MaxValue); Array.Fill(mny, int.MaxValue); Array.Fill(mxx, int.MinValue); Array.Fill(mxy, int.MinValue);
            foreach (var (qx, qy, pj) in pixPanel)
            {
                if (qx < mnx[pj]) mnx[pj] = qx; if (qx > mxx[pj]) mxx[pj] = qx;
                if (qy < mny[pj]) mny[pj] = qy; if (qy > mxy[pj]) mxy[pj] = qy;
            }
            foreach (var (qx, qy, pj) in pixPanel)
            {
                if (qx != mnx[pj] && qx != mxx[pj] && qy != mny[pj] && qy != mxy[pj]) continue;
                uint cb = ColPanel[pj];
                if (qx >= 0 && qx < Ancho) Pantalla[qy * Ancho + qx] = cb;
                else if (qx < 0) { int li = qy * MargenLatAct + qx + MargenLatAct; LatIzq[li] = cb | 0xFF000000; MezIzq[li] = 0; }
                else { int li = qy * MargenLatAct + qx - Ancho; LatDer[li] = cb | 0xFF000000; MezDer[li] = 0; }
            }
        }
    }

    // Orden de los 8 pixeles dentro de la palabra larga de una fila del caracter: el pixel de la izquierda esta en el nibble BAJO
    // (probado a ojo con la fuente de la ROM 0x1198D8: con el nibble alto a la izquierda las letras salen espejadas).
    static readonly int[] Corr = { 0, 4, 8, 12, 16, 20, 24, 28 };

    // Valor efectivo de un registro de line RAM en la linea y: solo se toma el de la linea si su sub-bloque esta habilitado en
    // 0x620000 + 0x200 * (grupo - 4) (bit del sub-bloque, palabra de la misma linea); si no, sigue valiendo el de la linea anterior (EV-324) [?]
    // Cache por frame (se vacia en Dibujar): antes se recorria la columna 0..y en cada pixel de sprite y el titulo bajaba a ~20 fps
    // (dibujo ~50 ms por frame; los ojos del titulo se veian lentos). Mismo resultado: Dibujar no escribe la line RAM.
    readonly Dictionary<uint, ushort[]> lineas = new();
    ushort Linea(uint reg, int y)
    {
        if (!lineas.TryGetValue(reg, out var col))
        {
            uint g = (reg >> 12) & 15, sb = (reg >> 9) & 3;
            col = new ushort[Alto]; ushort v = 0;
            for (int l = 0; l < Alto; l++)
            {
                if (((m.W(0x620000 + 0x200 * (g - 4) + 0x3E + 2u * (uint)l) >> (int)sb) & 1) != 0) v = m.W(reg + 0x3E + 2u * (uint)l);
                col[l] = v;
            }
            lineas[reg] = col;
        }
        return col[y];
    }

    public static uint Mezclar(uint a, uint b, int fa, int fb)
    {
        uint r = 0;
        for (int sh = 0; sh < 24; sh += 8) r |= (uint)Math.Min(255, ((int)((a >> sh) & 255) * fa + (int)((b >> sh) & 255) * fb) / 8) << sh;
        return r;
    }

    // Capa de pivote: dibujos de 8 x 8 en 0x630000 (tile = columna * 32 + fila), color en la celda de texto 0x61C000 (bits 9-14) (EV-322) [?]
    void DibujarPivote()
    {
        // Scroll del pivote: 0x104A06 pasa W(0x40028C) + 0x29 a 0x660018 (X) y W(0x4002A0) + 0x1F a 0x66001A (Y). El plano mide 512 x 256 y la
        // pantalla (x, y) muestra el pixel (x - X, y - Y) (signo contrario al de las capas; comprobado con Y en el nivel 28, EV-416) [?] X sin comprobar
        int sxp = (short)m.W(0x40028C), syp = (short)m.W(0x4002A0);
        if (previo != null) { sxp = Interp(previo.PivX, sxp, 512, 64); syp = Interp(previo.PivY, syp, 256, 64); }   // Fps > 60 (solo copia)
        for (int sy = 0; sy < Alto; sy++)
        {
            if ((Linea(0x626000, sy) & 0x2000) == 0) continue;   // bit 13 de W(0x62603E) de la linea: pivote visible (en 0 en la banda del marcador, EV-416) [?]
            int py = (sy - syp) & 255, fy = py >> 3, y = py & 7, prio = Linea(0x627200, sy) & 15;   // prioridad: nibble bajo de W(0x62723E) de la linea (EV-358)
            for (int sx = 0; sx < Ancho; sx++)
            {
                int px = (sx - sxp) & 511, fx = px >> 3, x = px & 7;
                uint pix = (m.L((uint)(0x630000 + 32 * (fx * 32 + fy) + 4 * y)) >> Corr[x]) & 15;
                if (pix == 0) continue;
                int ix = sy * Ancho + sx;
                ushort celda = m.W((uint)(0x61C000 + 128 * (((sy - syp) & 511) >> 3) + 2 * fx));   // el color sale de la celda de texto (64 filas: vuelta cada 512 px)
                if (PrioridadActiva && prio < PrioPixel[ix])
                {
                    // debajo de una capa translucida (A/B) el pivote se ve mezclado con ella, igual que los sprites (ronda 17: paredes bajo el agua, MAME) [?]
                    int mc = ModoPixel[ix];
                    if ((ColorCapa[ix] & 0x80000000u) != 0 && (mc == 1 || mc == 2))
                    {
                        ushort bc = Linea(0x626200, sy);
                        int fsc = mc == 1 ? Math.Min(8, 15 - ((bc >> 8) & 15)) : Math.Min(8, 15 - (bc & 15));
                        int fdc = mc == 1 ? Math.Min(8, bc >> 12) : Math.Min(8, (bc >> 4) & 15);
                        if (fsc != 8 || fdc != 0) Pantalla[ix] = Mezclar(ColorCapa[ix] & 0xFFFFFF, m.L(0x440000 + 64u * (uint)((celda >> 9) & 0x3F) + 4 * pix) & 0xFFFFFF, fsc, fdc);
                    }
                    continue;
                }
                Pantalla[ix] = m.L(0x440000 + 64u * (uint)((celda >> 9) & 0x3F) + 4 * pix) & 0xFFFFFF; PrioPixel[ix] = (byte)prio; ModoPixel[ix] = 0; ColorCapa[ix] = 0;
            }
        }
    }

    /// <summary>Solo --ventana WIDESCREEN: marco del nivel continuado hacia afuera, para las columnas de juego x0 .. x0 + ancho - 1 (fuera de 0..319).
    /// El marco es la pared tipo 1 de LevelMapDraw (0x547C) en la capa de pivote: columnas 0-1 y 38-39 del mapa de 40, filas 2..27, atributo
    /// W(0x55D8) (+0x600 con B(0x407FE9) bit 0), dibujo 8 x 8 = 0x16600 + 32 * patron[(fila % h) * w + (columna % w)], patron =
    /// L(0x1F064 + 0x18 * W(0x40C246) + W(0x55C4)) (w x h: 1x1, 2x2 o 4x4 segun el estilo). Solo pivote: sin sprites, capas ni texto.
    /// Si la columna real del borde no tiene el dibujo del patron (scroll entre rondas con otro estilo) copia la columna real de la misma paridad.</summary>
    public void MarcoLateral(uint[] buf, int x0, int ancho)
    {
        Array.Fill(buf, 0u);
        int sxp = (short)m.W(0x40028C), syp = (short)m.W(0x4002A0);
        uint def = m.L(0x1F064 + 0x18u * m.W(0x40C246) + m.W(0x55C4));
        int pw = m.B(def), ph = m.B(def + 1);
        if (pw == 0 || ph == 0) return;
        ushort aPared = m.W(0x55D8);
        for (int sy = 0; sy < Alto; sy++)
        {
            if ((Linea(0x626000, sy) & 0x2000) == 0) continue;   // misma regla de visibilidad por linea que DibujarPivote
            int py = (sy - syp) & 255, fy = py >> 3, y = py & 7, my = ((fy - 2) % ph + ph) % ph;
            uint filaCelda = (uint)(0x61C000 + 128 * (((sy - syp) & 511) >> 3));
            for (int lado = 0; lado < 2; lado++)
            {
                int fuente = lado == 0 ? 0 : 39;                 // columna real del borde (izquierda / derecha)
                ushort celda = m.W(filaCelda + 2u * (uint)fuente);
                if (celda != aPared && celda != aPared + 0x600) continue;   // no es pared (fila fuera del mapa, texto)
                uint real = (uint)(0x630000 + 32 * (fuente * 32 + fy));
                uint esperado = 0x16600 + 32u * m.W(def + 2 + 2u * (uint)(my * pw + fuente % pw));
                bool patron = true;
                for (uint k = 0; k < 32; k += 4) if (m.L(real + k) != m.L(esperado + k)) { patron = false; break; }
                uint pal = 0x440000 + 64u * (uint)((celda >> 9) & 0x3F);
                for (int i = 0; i < ancho; i++)
                {
                    int px = x0 + i - sxp, fx = px >> 3, x = px & 7;
                    if (lado == 0 ? fx >= 0 : fx < 40) continue;
                    uint src = patron ? 0x16600 + 32u * m.W(def + 2 + 2u * (uint)(my * pw + (fx % pw + pw) % pw))
                                      : (uint)(0x630000 + 32 * (((lado == 0 ? 0 : 38) + (fx & 1)) * 32 + fy));
                    uint pix = (m.L(src + 4u * (uint)y) >> Corr[x]) & 15;
                    if (pix != 0) buf[sy * ancho + i] = m.L(pal + 4 * pix) & 0xFFFFFF;
                }
            }
        }
    }

    /// <summary>Solo --ventana WIDESCREEN, pre-nivel 1 (Game.FondoIntro): continua la capa 0 (fondo 0x6EB66, patron periodico de 1024 px, x & 1023) hacia afuera
    /// para las columnas de juego x0 .. x0 + ancho - 1 (fuera de 0..319), con el mismo scroll (0x40027C, Y 0x400290, por linea 0x62A000) y el mismo brillo
    /// de fundido (0x626200) que DibujarCapa. Solo capa 0 opaca (sin recortes ni mezcla). Solo lectura de RAM.</summary>
    /// <param name="modo">true solo en la seleccion de modo (Game.FondoModo): la capa 0 es una imagen unica de 20 columnas (320 px); fuera de 0..319 se refleja
    /// (periodo 640: x' = x mod 640, si x' &gt;= 320 entonces 639 - x') en vez de x &amp; 1023. false = como en el pre-nivel 1.</param>
    /// <param name="capa">capa de tiles a extender (0 por defecto; 3 = 0x616000 en la pantalla de records, Game.FondoRecords): registro 0x62B000, scroll por linea 0x62A000, X / Y 0x40027C / 0x400290 y celdas 0x610000 se toman con el paso de esa capa.</param>
    /// <param name="titulo">true solo en el titulo (Game.FondoTitulo, implica modo): las dos fases (capa 0 = nubes celestes, mapa 0x6FCCC; capa 3 = amarillo texturado, mapa 0x824A8, mezcla B
    /// que aparece con el fundido 0x626200); las capas 1 (blanca fuera de pantalla) y 2 (cartel) no se extienden.</param>
    public void FondoLateral(uint[] buf, int x0, int ancho, bool modo = false, bool titulo = false, int capa = 0)
    {
        Array.Fill(buf, 0u);
        if (gfxTiles == null) return;
        byte[] pg = m.Pagina(0x61);
        if (titulo) { FondoLateralTitulo(buf, x0, ancho, pg); return; }
        int sx0 = (short)m.W((uint)(0x40027C + 4 * capa)), sy0 = (short)m.W((uint)(0x400290 + 4 * capa));
        for (int y = 0; y < Alto; y++)
        {
            ushort r = Linea((uint)(0x62B000 + 0x200 * capa), y);
            if ((r & 0x2000) == 0 || (r & 0xC000) != 0) continue;
            ushort bv = Linea(0x626200, y);
            if (bv == 0xFFFF) continue;
            int s = Math.Min(8, 15 - ((bv >> 8) & 15)) + Math.Min(8, 15 - (bv & 15));
            int sx = sx0 + FilaSigno * ((short)Linea((uint)(0x62A000 + 0x200 * capa), y) >> 6), ly = (y + sy0) & 511, ultCol = -1;
            ushort at = 0, t = 0;
            for (int i = 0; i < ancho; i++)
            {
                int lx = (x0 + i + sx) & 1023, col16;
                if (modo) { int mx = ((x0 + i + sx) % 640 + 640) % 640; lx = mx < 320 ? mx : 639 - mx; }
                col16 = lx >> 4;
                if (col16 != ultCol)
                {
                    int e = (int)((0x610000u + 0x2000u * (uint)capa + (uint)((ly >> 4) * 256 + col16 * 4)) & 0xFFFF);
                    at = (ushort)(pg[e] << 8 | pg[e + 1]); t = (ushort)(pg[e + 2] << 8 | pg[e + 3]); ultCol = col16;
                }
                if (t == 0) continue;
                int gx = (at & 0x4000) != 0 ? 15 - (lx & 15) : lx & 15, gy = (at & 0x8000) != 0 ? 15 - (ly & 15) : ly & 15;
                int pix = (gfxTiles[t * 128 + 8 * gy + 4 * (gx >> 3) + OrdenTile[(gx >> 1) & 3]] >> (4 * (gx & 1))) & 15;
                int planos = (at >> 10) & 3;
                if (gfxAltos != null && planos != 0)
                {
                    uint h = (uint)(t * 64 + 4 * gy + 2 * (gx >> 3));
                    pix |= ((gfxAltos[h] >> (gx & 7)) & 1) << 4;
                    if (planos == 3) pix |= ((gfxAltos[h + 1] >> (gx & 7)) & 1) << 5;
                }
                if (pix == 0) continue;
                uint c = palCapa[(at & 0x1FF) * 16 + pix];
                if (s != 8) c = Mezclar(c, 0, s, 0);
                buf[y * ancho + i] = c;
            }
        }
    }

    // Titulo (WIDESCREEN): capas 0 y 3 por prioridad (nibble bajo de 0x62B000 + 0x200 k, mayor arriba) con la misma mezcla A / B que DibujarCapa (fs / fd de 0x626200) y el
    // brillo final solo en los pixeles sin mezcla. Imagen unica de 320 px reflejada fuera de 0..319 (periodo 640). Sin planos de recorte (el titulo no los usa). Solo lectura.
    void FondoLateralTitulo(uint[] buf, int x0, int ancho, byte[] pg)
    {
        var mezclado = new bool[ancho];
        for (int y = 0; y < Alto; y++)
        {
            ushort bv = Linea(0x626200, y);
            if (bv == 0xFFFF) continue;
            Array.Clear(mezclado);
            foreach (var (k, r) in new[] { 0, 3 }.Select(k => (k, r: Linea((uint)(0x62B000 + 0x200 * k), y))).Where(c => (c.r & 0x2000) != 0 && (c.r & 0xC000) != 0xC000).OrderBy(c => c.r & 15).ThenBy(c => c.k))
            {
                int mz = (r >> 14) & 3, fs = 8, fd = 0;
                if (mz == 1) { fs = Math.Min(8, 15 - ((bv >> 8) & 15)); fd = Math.Min(8, bv >> 12); }
                else if (mz == 2) { fs = Math.Min(8, 15 - (bv & 15)); fd = Math.Min(8, (bv >> 4) & 15); }
                uint baseCapa = (uint)(0x610000 + 0x2000 * k);
                int sx = (short)m.W((uint)(0x40027C + 4 * k)) + FilaSigno * ((short)Linea((uint)(0x62A000 + 0x200 * k), y) >> 6), sy0 = (short)m.W((uint)(0x400290 + 4 * k)), ly = (y + sy0) & 511, ultCol = -1;
                ushort at = 0, t = 0;
                for (int i = 0; i < ancho; i++)
                {
                    int mx = ((x0 + i + sx) % 640 + 640) % 640, lx = mx < 320 ? mx : 639 - mx, col16 = lx >> 4;
                    if (col16 != ultCol)
                    {
                        int e = (int)((baseCapa + (uint)((ly >> 4) * 256 + col16 * 4)) & 0xFFFF);
                        at = (ushort)(pg[e] << 8 | pg[e + 1]); t = (ushort)(pg[e + 2] << 8 | pg[e + 3]); ultCol = col16;
                    }
                    if (t == 0) continue;
                    int gx = (at & 0x4000) != 0 ? 15 - (lx & 15) : lx & 15, gy = (at & 0x8000) != 0 ? 15 - (ly & 15) : ly & 15;
                    int pix = (gfxTiles![t * 128 + 8 * gy + 4 * (gx >> 3) + OrdenTile[(gx >> 1) & 3]] >> (4 * (gx & 1))) & 15;
                    int planos = (at >> 10) & 3;
                    if (gfxAltos != null && planos != 0)
                    {
                        uint h = (uint)(t * 64 + 4 * gy + 2 * (gx >> 3));
                        pix |= ((gfxAltos[h] >> (gx & 7)) & 1) << 4;
                        if (planos == 3) pix |= ((gfxAltos[h + 1] >> (gx & 7)) & 1) << 5;
                    }
                    if (pix == 0) continue;
                    uint c = palCapa[(at & 0x1FF) * 16 + pix];
                    int ix = y * ancho + i;
                    if (mz != 0) { if (fs != 8 || fd != 0) c = Mezclar(c, buf[ix], fs, fd); mezclado[i] = true; }
                    else mezclado[i] = false;
                    buf[ix] = c;
                }
            }
            int s = Math.Min(8, 15 - ((bv >> 8) & 15)) + Math.Min(8, 15 - (bv & 15));
            if (s != 8) for (int i = 0; i < ancho; i++) if (!mezclado[i] && buf[y * ancho + i] != 0) buf[y * ancho + i] = Mezclar(buf[y * ancho + i], 0, s, 0);
        }
    }

    /// <summary>Solo --ventana con BlackBackground=T: si devuelve true, no se dibuja la capa 0x610000 (fondo de la ronda). null = como siempre.</summary>
    public Func<bool>? SinCapaCero;

    // ---- Fps > 60 (Bubblememories.cfg, solo --ventana): la logica sigue a 60 Hz y el dibujo interpola entre la pasada anterior (Capturar antes
    // de g.Frame) y la ultima. Solo posiciones: origen de sprites (cabezas de bloque / origenes nuevos; el origen global A / 5 / B va incluido en
    // la posicion) y scroll entero de las 4 capas y del pivote. NO: tile, color, paleta, zoom, fundidos, line RAM (ni scroll por linea 0x62A000),
    // contenido de capas. Nunca escribe la RAM. Con previo == null (Fps = 60 y todos los demas modos) el dibujo es exactamente el de siempre.
    public sealed class Instante
    {
        public const int N = 0x8000 / 16;
        public readonly int[] X = new int[N], Y = new int[N];
        public readonly ushort[] W0 = new ushort[N], W4 = new ushort[N];
        public readonly byte[] F = new byte[N];             // bit 0: X de origen nuevo, bit 1: Y de origen nuevo (0 = pieza que hereda / no sprite)
        public readonly ushort[] OrgX = new ushort[N], OrgY = new ushort[N];   // origen del objeto dueno (Sprites.OrgX / OrgY)
        public readonly Dictionary<ulong, int> Mapa = new();  // (dueno << 16 | pieza) -> entrada; solo entradas con dueno y origen nuevo
        public readonly int[] CapaX = new int[4], CapaY = new int[4];
        public int PivX, PivY;
    }
    const int SaltoSprite = 16;                              // salto mayor (px): teletransporte o reuso de la entrada, no se interpola
    Instante? previo;
    float alfa = 1f;
    /// <summary>Fps &gt; 60: duenos de las entradas (Sprites.Dueno / Pieza) para emparejar por objeto y no por indice. null = por indice.</summary>
    public Sprites? Spr;
    /// <summary>Prueba (solo dibujo interpolado, entradas con tile): [sin dueno / con dueno, interpolada / con cambio de tile / sin pareja].</summary>
    public readonly long[,] Cuenta = new long[2, 3];
    public Dictionary<uint, long[]>? PorDueno;               // prueba: lo mismo por objeto dueno (null = no se cuenta)

    /// <summary>Anota en s el estado visible actual (banco de sprites mostrado y scroll), para usarlo como "pasada anterior". Solo lee la RAM.</summary>
    public void Capturar(Instante s)
    {
        Array.Clear(s.F); s.Mapa.Clear();
        for (int k = 0; k < 4; k++) { s.CapaX[k] = (short)m.W((uint)(0x40027C + 4 * k)); s.CapaY[k] = (short)m.W((uint)(0x400290 + 4 * k)); }
        s.PivX = (short)m.W(0x40028C); s.PivY = (short)m.W(0x4002A0);
        var p = previo; previo = null;
        DibujarSprites(s);
        previo = p;
    }

    /// <summary>Dibujo interpolado: a = 0 muestra la pasada anterior (ant), a = 1 la ultima. a &gt;= 1 o ant null: Dibujar() de siempre.</summary>
    public void Dibujar(float a, Instante? ant)
    {
        if (ant == null || a >= 1f) { Dibujar(); return; }
        previo = ant; alfa = Math.Max(0f, a);
        try { Dibujar(); } finally { previo = null; alfa = 1f; }
    }

    // ant -> act con vuelta modulo mod (0 = sin vuelta); salto mayor que max: sin interpolar. a = 1 da act.
    int Interp(int ant, int act, int mod, int max)
    {
        int d = act - ant;
        if (mod > 0) { d %= mod; if (d >= mod / 2) d -= mod; else if (d < -mod / 2) d += mod; }
        if (Math.Abs(d) > max) return act;
        return act - (int)MathF.Round(d * (1f - alfa));
    }

    /// <summary>Solo --ventana WIDESCREEN con FourPlayers=T (paneles de P3 / P4 en las barras, Game.PanelesLaterales): los pixeles de sprites con
    /// X en -MargenLat..-1 van a LatIzq y los de 320..320 + MargenLat - 1 a LatDer (MargenLat x Alto; bit 24 = hay pixel). Sin esto se recortan.</summary>
    public bool SpritesLaterales { get => lateralesBase || LateralesIntro; set => lateralesBase = value; }
    bool lateralesBase;
    /// <summary>Solo --ventana WIDESCREEN + pre-nivel 1 (Game.FondoIntro, lo fija Ventana): activa SpritesLaterales para que los sprites que cruzan las barras
    /// (burbujas en traslacion) se vean encima del fondo extendido (FondoLateral) y no se recorten.</summary>
    public bool LateralesIntro;
    /// <summary>Solo --ventana WIDESCREEN + intro de TAITO (Game.IntroTaito, lo fija Ventana): recorta los sprites a 0..319; las barras quedan negras opacas.</summary>
    public bool RecorteIntroTaito;
    /// <summary>Toque port: lo pone Game.BossEnd solo con FourPlayers=T mientras dura el destello (capas C / D); ver Video.Dibujar (prioridad de sprites P3 / P4).</summary>
    public static bool DestelloP34;
    public const int MargenLat = 32;
    /// <summary>Margen solo para la intro WIDESCREEN (LateralesIntro): las burbujas giran hasta ~128 px fuera de la pantalla.</summary>
    public const int MargenLatIntro = 128;
    /// <summary>Margen vigente del cuadro (fijado en Dibujar): MargenLatIntro con LateralesIntro, MargenLat en los demas casos. Es el ancho de fila de LatIzq / LatDer.</summary>
    public int MargenLatAct = MargenLat;
    public readonly uint[] LatIzq = new uint[MargenLatIntro * Alto], LatDer = new uint[MargenLatIntro * Alto];
    /// <summary>Por pixel lateral: 0 = opaco; fs + 1 = burbuja translucida de la intro (Ventana la mezcla con el fondo de la barra: fs / 8 - fs).</summary>
    public readonly byte[] MezIzq = new byte[MargenLatIntro * Alto], MezDer = new byte[MargenLatIntro * Alto];

    public void Dibujar()
    {
        Array.Fill(Pantalla, 0u);
        MargenLatAct = LateralesIntro ? MargenLatIntro : MargenLat;
        if (SpritesLaterales) { Array.Clear(LatIzq); Array.Clear(LatDer); Array.Clear(MezIzq); Array.Clear(MezDer); }
        lineas.Clear();
        if (ModoPixel.Length != Pantalla.Length) { ModoPixel = new byte[Pantalla.Length]; FondoModo = new uint[Pantalla.Length]; ModoFondo = new byte[Pantalla.Length]; PrioPixel = new byte[Pantalla.Length]; Modo3 = new bool[Pantalla.Length]; ColorCapa = new uint[Pantalla.Length]; }
        Array.Fill(Modo3, false);
        Array.Fill(ColorCapa, 0u);
        Array.Fill(PrioPixel, (byte)0);
        Array.Fill(ModoPixel, (byte)0);
        ArmarPaletaCapa();
        bool sinCapa0 = SinCapaCero?.Invoke() == true;      // BlackBackground=T (solo --ventana): sin el fondo de la ronda (capa 0), queda negro
        // Capas 0x610000 + 0x2000 * k en orden de prioridad (nibble bajo del registro 0x62B000 + 0x200 * k, linea 0), con el bit 13 y sin el bit 15.
        // PENDIENTE: prioridad por linea, mezcla (bits 14-15), prioridad de sprites, scroll.
        for (int y = 0; y < Alto; y++)                       // por linea: registro de capa efectivo (EV-324)
        {
            var capas = Enumerable.Range(0, 4).Select(k => (k, r: Linea((uint)(0x62B000 + 0x200 * k), y))).Where(c => (c.r & 0x2000) != 0 && (c.r & 0xC000) != 0xC000 && (SoloCapa < 0 || SoloCapa == c.k) && !(sinCapa0 && c.k == 0))
                                  .OrderBy(c => c.r & 15).ThenBy(c => c.k);   // numero MAYOR arriba (EV-320)
            foreach (var c in capas) DibujarCapa(c.k, y, c.r);
        }
        DibujarPivote();                                     // capas y pivote primero (dejan su prioridad por pixel); despues los sprites
        DibujarSprites();                                    // el texto va encima
        for (int y = 0; y < Alto; y++)                       // W(0x62623E) efectiva = 0xFFFF (fuente 0 en A y B): linea en negro (frames 1165..1168 del titulo, EV-420) [?]
        {
            ushort bv = Linea(0x626200, y);
            if (bv == 0xFFFF) { Array.Fill(Pantalla, 0u, y * Ancho, Ancho); continue; }
            // Pixel opaco (capa, pivote o sprite sin mezcla): sale con brillo (fuente A + fuente B) / 8 = (min(8, 15 - n2) + min(8, 15 - n0)) / 8.
            // Probado en MAME forzando W(0x62623E) con el logo de TAITO: BBBB y FBFB normal, BFBB y BBBF a la mitad, BFBF negro (tambien los sprites de
            // modo 0; los de modo 3, como el cartel "Wait a Moment", y el texto no). Sin esto el logo se veia 1 frame en la pasada 270 (BFBF de fade_set_A_end 0x6BB2) y 1 frame de mas en la 813 [?] saturacion > 8
            int s = Math.Min(8, 15 - ((bv >> 8) & 15)) + Math.Min(8, 15 - (bv & 15));
            if (s == 8) continue;
            for (int ix = y * Ancho; ix < (y + 1) * Ancho; ix++)
                if (ModoPixel[ix] == 0 && !Modo3[ix] && Pantalla[ix] != 0) Pantalla[ix] = Mezclar(Pantalla[ix], 0, s, 0);
        }
        for (int fy = 0; fy < Alto / 8; fy++)
            for (int fx = 0; fx < Ancho / 8; fx++)
            {
                ushort celda = m.W((uint)(0x61C000 + 128 * fy + 2 * fx));
                int car = celda & 0xFF;
                if (car == 0) continue;
                uint pal = 0x440000 + 64u * (uint)((celda >> 9) & 0x3F);
                bool espejo = (celda & 0x100) != 0;
                for (int y = 0; y < 8; y++)
                {
                    uint fila = m.L((uint)(0x61E000 + 32 * car + 4 * y));
                    for (int x = 0; x < 8; x++)
                    {
                        uint px = (fila >> Corr[espejo ? 7 - x : x]) & 15;
                        if (px != 0) Pantalla[(8 * fy + y) * Ancho + 8 * fx + x] = m.L(pal + 4 * px) & 0xFFFFFF;
                    }
                }
            }
    }

    /// <summary>Guarda la pantalla como PNG (ampliada "escala" veces), sin dependencias externas.</summary>
    public void GuardarPng(string ruta, int escala = 2)
    {
        int w = Ancho * escala, h = Alto * escala;
        var crudo = new byte[h * (1 + 3 * w)];
        for (int y = 0, p = 0; y < h; y++)
        {
            crudo[p++] = 0;
            for (int x = 0; x < w; x++)
            {
                uint c = Pantalla[(y / escala) * Ancho + x / escala];
                crudo[p++] = (byte)(c >> 16); crudo[p++] = (byte)(c >> 8); crudo[p++] = (byte)c;
            }
        }
        using var f = File.Create(ruta);
        f.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        var ihdr = new byte[13];
        Be(ihdr, 0, (uint)w); Be(ihdr, 4, (uint)h); ihdr[8] = 8; ihdr[9] = 2;
        Trozo(f, "IHDR", ihdr);
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(crudo);
            Trozo(f, "IDAT", ms.ToArray());
        }
        Trozo(f, "IEND", Array.Empty<byte>());
    }

    static void Be(byte[] b, int i, uint v) { b[i] = (byte)(v >> 24); b[i + 1] = (byte)(v >> 16); b[i + 2] = (byte)(v >> 8); b[i + 3] = (byte)v; }

    static void Trozo(Stream f, string tipo, byte[] datos)
    {
        var cab = new byte[4]; Be(cab, 0, (uint)datos.Length); f.Write(cab);
        var t = System.Text.Encoding.ASCII.GetBytes(tipo); f.Write(t); f.Write(datos);
        uint crc = 0xFFFFFFFF;
        foreach (byte x in t.Concat(datos)) { crc ^= x; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1; }
        Be(cab, 0, ~crc); f.Write(cab);
    }
}

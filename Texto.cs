namespace BubbleMemories.Port;

/// <summary>
/// Capa de texto (traps A001, A002, A008, A00C, A00D, A00E, A045; rutinas 0x1053C0..0x1059FF). Celdas de 2 bytes en 0x61C000,
/// 64 columnas x 64 filas (fila = 128 bytes), celda = atributo &lt;&lt; 8 | caracter. L(0x400758) cursor, W(0x40075C) / W(0x40075E) origen
/// X / Y, W(0x400760) largo maximo de A008, B(0x400762) atributo actual (color * 2). Las cadenas se leen de la memoria por direccion.
/// </summary>
public sealed class Texto
{
    readonly Mem m;
    public Texto(Mem mem) { m = mem; }

    /// <summary>0x1057D6: cursor = 0x61C000 + 2 * (x &amp; 63) + 128 * (y &amp; 63).</summary>
    public void CursorSet(int x, int y) => m.L(0x400758, (uint)(0x61C000 + 2 * (x & 63) + 128 * (y & 63)));

    /// <summary>A002 (0x1059CE): cursor a (0, 0) y borra toda la capa.</summary>
    public void ClearAll()
    {
        CursorSet(0, 0);
        for (uint p = 0x61C000; p < 0x61E000; p += 4) m.L(p, 0);
    }

    /// <summary>A045 (0x1053C0): borra una fila (64 celdas).</summary>
    public void RowClear(int fila)
    {
        CursorSet(0, fila);
        uint p = m.L(0x400758);
        for (int k = 0; k < 32; k++, p += 4) m.L(p, 0);
    }

    /// <summary>A00D (0x1057C4): mueve el cursor, sin sumar el origen.</summary>
    public void Locate(int y, int x) => CursorSet(x, y);

    void Emit(int ch) { uint c = m.L(0x400758); m.W(c, (ushort)(m.B(0x400762) << 8 | (byte)ch)); m.L(0x400758, c + 2); }

    /// <summary>A00C (0x10579C): escribe la cadena en el cursor con el atributo actual.</summary>
    public void Puts(uint s) { for (; m.B(s) != 0; s++) Emit(m.B(s)); }

    /// <summary>A008 (0x105906): cadena en (x, y) + origen, con color; como mucho W(0x400760) caracteres.</summary>
    public void PrintAt(uint s, int color, int y, int x)
    {
        CursorSet(x + m.W(0x40075C), y + m.W(0x40075E));
        uint c = m.L(0x400758); int attr = (byte)(color << 1) << 8;
        for (int n = m.W(0x400760); n > 0 && m.B(s) != 0; n--, c += 2) m.W(c, (ushort)(attr | m.B(s++)));
        m.L(0x400758, c);
    }

    /// <summary>A001 (0x105972): hexadecimal de "cifras" cifras alineado a la derecha.</summary>
    public void PrintHex(uint v, int color, int cifras, int y, int x)
    {
        CursorSet(x + m.W(0x40075C) + cifras, y + m.W(0x40075E));
        uint c = m.L(0x400758);
        for (int n = ((cifras - 1) & 7) + 1; n > 0; n--, v >>= 4) { c -= 2; m.W(c, (ushort)((color << 9) | "0123456789ABCDEF"[(int)(v & 15)])); }
    }

    /// <summary>A00E (0x105400, nucleo 0x10542C): formato leido de la memoria; argumentos en orden: %d %i %u %c %C toman una palabra
    /// (short / ushort / int), %x una palabra larga (uint), %s una direccion (uint).</summary>
    public void Printf(uint f, params object[] args)
    {
        int ia = 0; var num = new char[16];
        for (; ; )
        {
            int c = m.B(f++); if (c == 0) break;
            if (c != '%') { Emit(c); continue; }
            int ancho = 0, prec = 0; bool punto = false;
            for (; ; )
            {
                c = m.B(f++);
                if (c == '%') { Emit('%'); break; }
                if (c == '.') { punto = true; continue; }
                if (c == 's')
                {
                    uint s = Convert.ToUInt32(args[ia++]); int n = 0; while (m.B(s + (uint)n) != 0) n++;
                    for (int k = ancho != 0 ? ancho - (prec != 0 ? prec : n) : 0; k > 0; k--) Emit(' ');
                    for (int k = prec != 0 ? prec : n; k > 0; k--) Emit(m.B(s++));
                    break;
                }
                if (c == 'x')
                {
                    uint v = Convert.ToUInt32(args[ia++]); int n = 0;
                    if (v == 0) num[n++] = '0';
                    else { bool visto = false; for (int k = 7; k >= 0; k--) { int h = (int)(v >> 4 * k) & 15; if (h != 0 || visto) { visto = true; num[n++] = "0123456789ABCDEF"[h]; } } }
                    for (int k = ancho != 0 ? ancho - (prec != 0 ? prec : n) : 0; k > 0; k--) Emit(' ');
                    if (prec > n) { for (int k = prec - n; k > 0; k--) Emit('0'); for (int k = 0; k < n; k++) Emit(num[k]); }
                    else if (prec != 0) for (int k = n - prec; k < n; k++) Emit(num[k]);
                    else for (int k = 0; k < n; k++) Emit(num[k]);
                    break;
                }
                if (c == 'd' || c == 'i' || c == 'u')
                {
                    int w = Convert.ToInt32(args[ia++]);
                    int v = c == 'u' ? (ushort)w : (short)w;
                    bool neg = v < 0; if (neg) v = -v;
                    int n = 0;
                    if (v == 0) num[n++] = '0';
                    else { string t = ((ushort)v).ToString(); foreach (char ch in t) num[n++] = ch; }
                    int ns = n + (neg ? 1 : 0);
                    for (int k = ancho != 0 ? ancho - (prec != 0 ? prec : ns) : 0; k > 0; k--) Emit(' ');
                    if (neg) Emit('-');
                    for (int k = prec != 0 ? prec - ns : 0; k > 0; k--) Emit('0');
                    for (int k = 0; k < n; k++) Emit(num[k]);
                    break;
                }
                if (c == 'c') { Emit(Convert.ToInt32(args[ia++])); break; }
                if (c == 'C') { int v = ancho; if (!punto) v = Convert.ToInt32(args[ia++]); m.B(0x400762, (byte)(v << 1)); break; }
                if (c >= '0' && c <= '9') { if (punto) prec = prec * 10 + (c - '0'); else ancho = ancho * 10 + (c - '0'); continue; }
                break;
            }
        }
    }
}

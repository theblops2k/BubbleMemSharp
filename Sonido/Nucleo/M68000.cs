// Nucleo Motorola 68000 (fase 1 del audio). Interpretado, sin modelo de ciclos exacto.
// Ciclos: aproximados (4 por acceso de palabra al bus + extras de mul/div/desplazamientos); solo informativos.
// Instrucciones no implementadas: se registran en NoImplementadas y la CPU se detiene (no se inventan).
using System.Runtime.CompilerServices;

namespace Sonido.Nucleo;

public interface IBus68k
{
    byte Read8(uint a);
    ushort Read16(uint a);
    void Write8(uint a, byte v);
    void Write16(uint a, ushort v);
}

public sealed class M68000
{
    public readonly uint[] D = new uint[8];
    public readonly uint[] A = new uint[8];   // A[7] = puntero de pila activo
    public uint PC;
    public ushort SR;
    uint _otroSP;                             // USP si estamos en supervisor, SSP si en usuario
    public bool Detenida;                     // instruccion no implementada o doble falla
    public bool Parada;                       // STOP: espera interrupcion
    public int NivelIrq;                      // 0 = sin pedido; 1..7 autovector
    public long Pasos, Ciclos;
    public uint PcInstr;                      // direccion de la instruccion en curso
    public ushort Op;
    public string? Motivo;
    public readonly Dictionary<string, int> NoImplementadas = new();
    public Action<int, uint>? AlExcepcion;    // (vector, pc de la instruccion)
    public Func<int, int>? VectorIrq;         // ciclo IACK: nivel -> numero de vector (null o <0 = autovector)
    public bool IrqPendiente => NivelIrq > 0 && (NivelIrq > ((SR >> 8) & 7) || NivelIrq == 7);

    readonly IBus68k _bus;
    public M68000(IBus68k bus) { _bus = bus; }

    // ---------------- flags ----------------
    const int FC = 1, FV = 2, FZ = 4, FN = 8, FX = 16;
    bool C { get => (SR & FC) != 0; set => SR = (ushort)(value ? SR | FC : SR & ~FC); }
    bool V { get => (SR & FV) != 0; set => SR = (ushort)(value ? SR | FV : SR & ~FV); }
    bool Z { get => (SR & FZ) != 0; set => SR = (ushort)(value ? SR | FZ : SR & ~FZ); }
    bool N { get => (SR & FN) != 0; set => SR = (ushort)(value ? SR | FN : SR & ~FN); }
    bool X { get => (SR & FX) != 0; set => SR = (ushort)(value ? SR | FX : SR & ~FX); }
    bool Super => (SR & 0x2000) != 0;

    public void PonerSR(ushort v)
    {
        v &= 0xA71F;
        bool antes = Super, despues = (v & 0x2000) != 0;
        if (antes != despues) { (A[7], _otroSP) = (_otroSP, A[7]); }
        SR = v;
    }
    public uint USP { get => Super ? _otroSP : A[7]; set { if (Super) _otroSP = value; else A[7] = value; } }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] static uint Mask(int sz) => sz == 1 ? 0xFFu : sz == 2 ? 0xFFFFu : 0xFFFFFFFFu;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static uint Msb(int sz) => sz == 1 ? 0x80u : sz == 2 ? 0x8000u : 0x80000000u;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] static uint Sext(uint v, int sz) => sz == 1 ? (uint)(sbyte)v : sz == 2 ? (uint)(short)v : v;

    [MethodImpl(MethodImplOptions.AggressiveInlining)] void NZ(uint r, int sz) { r &= Mask(sz); SR = (ushort)((SR & ~(FN | FZ)) | (r == 0 ? FZ : 0) | ((r & Msb(sz)) != 0 ? FN : 0)); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void Logico(uint r, int sz) { r &= Mask(sz); SR = (ushort)((SR & ~(FN | FZ | FV | FC)) | (r == 0 ? FZ : 0) | ((r & Msb(sz)) != 0 ? FN : 0)); }

    uint Suma(uint d, uint s, int sz, bool conX, bool flags, bool fijaX = true) => SumaI(d, s, sz, conX, flags, fijaX);
    uint Resta(uint d, uint s, int sz, bool conX, bool fijaX = true) => RestaI(d, s, sz, conX, fijaX);
    // Cuerpos en linea: con argumentos constantes (manejadores especializados) el JIT pliega tamano / X / banderas.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    uint SumaI(uint d, uint s, int sz, bool conX, bool flags, bool fijaX)
    {
        uint m = Mask(sz), b = Msb(sz);
        d &= m; s &= m;
        uint r = (d + s + (conX && X ? 1u : 0u)) & m;
        if (flags)
        {
            bool c = (((s & d) | (~r & (s | d))) & b) != 0;
            int f = SR & ~(FC | FV | FN) & (fijaX ? ~FX : 0xFFFF);
            if (c) f |= fijaX ? FC | FX : FC;
            if (((s ^ r) & (d ^ r) & b) != 0) f |= FV;
            if ((r & b) != 0) f |= FN;
            if (conX) { if (r != 0) f &= ~FZ; } else f = r == 0 ? f | FZ : f & ~FZ;
            SR = (ushort)f;
        }
        return r;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    uint RestaI(uint d, uint s, int sz, bool conX, bool fijaX)
    {
        uint m = Mask(sz), b = Msb(sz);
        d &= m; s &= m;
        uint r = (d - s - (conX && X ? 1u : 0u)) & m;
        bool c = (((s & ~d) | (r & ~d) | (s & r)) & b) != 0;
        int f = SR & ~(FC | FV | FN) & (fijaX ? ~FX : 0xFFFF);
        if (c) f |= fijaX ? FC | FX : FC;
        if (((s ^ d) & (r ^ d) & b) != 0) f |= FV;
        if ((r & b) != 0) f |= FN;
        if (conX) { if (r != 0) f &= ~FZ; } else f = r == 0 ? f | FZ : f & ~FZ;
        SR = (ushort)f;
        return r;
    }

    bool Cond(int cc) => cc switch
    {
        0 => true, 1 => false,
        2 => !C && !Z, 3 => C || Z,
        4 => !C, 5 => C,
        6 => !Z, 7 => Z,
        8 => !V, 9 => V,
        10 => !N, 11 => N,
        12 => N == V, 13 => N != V,
        14 => !Z && N == V, _ => Z || N != V,
    };

    // ---------------- bus ----------------
    // Acceso directo opcional (mapa Taito EN, sin efectos laterales en el bus): RAM en 000000-03FFFF / FF0000-FFFFFF (64 KB espejada)
    // y programa desde C00000. null = todo por el bus. Mismo resultado que por el bus (BusTaitoEn.Read8/Write8 con esas zonas).
    public byte[]? RamDirecta;
    /// <summary>Programa desde C00000 (solo lectura). Al asignarlo se toma la tabla predecodificada de esa ROM (compartida, ver Pd).</summary>
    public byte[]? RomDirecta { get => _rom; set { _rom = value; _pd = value == null ? null : Predecodificada(value); } }
    byte[]? _rom;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] byte R8(uint a)
    {
        Ciclos += 4; a &= 0xFFFFFF;
        if (RamDirecta != null && (a < 0x40000 || a >= 0xFF0000)) return RamDirecta[a & 0xFFFF];
        if (RomDirecta != null && a - 0xC00000 < (uint)RomDirecta.Length) return RomDirecta[a - 0xC00000];
        TocoBus = true; return _bus.Read8(a);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] ushort R16(uint a)
    {
        Ciclos += 4; a &= 0xFFFFFE;
        if (RamDirecta != null && (a < 0x40000 || a >= 0xFF0000)) { uint i = a & 0xFFFF; return (ushort)(RamDirecta[i] << 8 | RamDirecta[i + 1]); }
        if (RomDirecta != null && a - 0xC00000 + 1 < (uint)RomDirecta.Length) { uint i = a - 0xC00000; return (ushort)(RomDirecta[i] << 8 | RomDirecta[i + 1]); }
        TocoBus = true; return _bus.Read16(a);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] uint R32(uint a) => ((uint)R16(a) << 16) | R16(a + 2);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void W8(uint a, uint v)
    {
        Ciclos += 4; a &= 0xFFFFFF;
        if (RamDirecta != null && (a < 0x40000 || a >= 0xFF0000)) { RamDirecta[a & 0xFFFF] = (byte)v; return; }
        TocoBus = true; _bus.Write8(a, (byte)v);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void W16(uint a, uint v)
    {
        Ciclos += 4; a &= 0xFFFFFE;
        if (RamDirecta != null && (a < 0x40000 || a >= 0xFF0000)) { uint i = a & 0xFFFF; RamDirecta[i] = (byte)(v >> 8); RamDirecta[i + 1] = (byte)v; return; }
        TocoBus = true; _bus.Write16(a, (ushort)v);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void W32(uint a, uint v) { W16(a, v >> 16); W16(a + 2, v); }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] uint RMem(uint a, int sz) => sz == 1 ? R8(a) : sz == 2 ? R16(a) : R32(a);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void WMem(uint a, int sz, uint v) { if (sz == 1) W8(a, v); else if (sz == 2) W16(a, v); else W32(a, v); }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] ushort F16() { ushort w = R16(PC); PC += 2; return w; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] uint F32() { uint h = F16(); return (h << 16) | F16(); }
    void Push16(uint v) { A[7] -= 2; W16(A[7], v); }
    void Push32(uint v) { A[7] -= 4; W32(A[7], v); }
    uint Pop16() { uint v = R16(A[7]); A[7] += 2; return v; }
    uint Pop32() { uint v = R32(A[7]); A[7] += 4; return v; }

    // ---------------- modos de direccionamiento ----------------
    enum K { Dr, Ar, Mem, Imm, Malo }
    struct Ea { public K k; public int r; public uint dir; public uint imm; }

    uint Indice(uint baseDir)
    {
        ushort ext = F16();
        int rn = (ext >> 12) & 7;
        uint x = (ext & 0x8000) != 0 ? A[rn] : D[rn];
        if ((ext & 0x0800) == 0) x = (uint)(short)x;
        Ciclos += 2;
        return baseDir + x + (uint)(sbyte)(ext & 0xFF);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)] Ea Dec(int modo, int reg, int sz)
    {
        Ea e = default; e.r = reg;
        switch (modo)
        {
            case 0: e.k = K.Dr; break;
            case 1: e.k = K.Ar; break;
            case 2: e.k = K.Mem; e.dir = A[reg]; break;
            case 3: e.k = K.Mem; e.dir = A[reg]; A[reg] += (uint)(sz == 1 && reg == 7 ? 2 : sz); break;
            case 4: A[reg] -= (uint)(sz == 1 && reg == 7 ? 2 : sz); e.k = K.Mem; e.dir = A[reg]; Ciclos += 2; break;
            case 5: e.k = K.Mem; e.dir = A[reg] + (uint)(short)F16(); break;
            case 6: e.k = K.Mem; e.dir = Indice(A[reg]); break;
            default:
                switch (reg)
                {
                    case 0: e.k = K.Mem; e.dir = (uint)(short)F16(); break;
                    case 1: e.k = K.Mem; e.dir = F32(); break;
                    case 2: { uint b = PC; e.k = K.Mem; e.dir = b + (uint)(short)F16(); break; }
                    case 3: { uint b = PC; e.k = K.Mem; e.dir = Indice(b); break; }
                    case 4: e.k = K.Imm; e.imm = sz == 4 ? F32() : sz == 2 ? F16() : (uint)(F16() & 0xFF); break;
                    default: e.k = K.Malo; break;
                }
                break;
        }
        return e;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] Ea DecOp(int sz) => Dec((Op >> 3) & 7, Op & 7, sz);

    [MethodImpl(MethodImplOptions.AggressiveInlining)] uint Rd(in Ea e, int sz) => e.k switch
    {
        K.Dr => D[e.r] & Mask(sz),
        K.Ar => A[e.r] & Mask(sz),
        K.Mem => RMem(e.dir, sz),
        _ => e.imm & Mask(sz),
    };
    [MethodImpl(MethodImplOptions.AggressiveInlining)] void Wr(in Ea e, int sz, uint v)
    {
        uint m = Mask(sz);
        switch (e.k)
        {
            case K.Dr: D[e.r] = (D[e.r] & ~m) | (v & m); break;
            case K.Ar: A[e.r] = v; break;
            case K.Mem: WMem(e.dir, sz, v); break;
        }
    }

    // ---------------- excepciones ----------------
    public void Reset()
    {
        SR = 0x2700; _otroSP = 0;
        A[7] = R32(0); PC = R32(4);
        Detenida = Parada = false;
    }

    void Excepcion(int vector, uint pcApilado)
    {
        AlExcepcion?.Invoke(vector, PcInstr);
        ushort viejo = SR;
        PonerSR((ushort)((SR | 0x2000) & 0x7FFF));
        Push32(pcApilado);
        Push16(viejo);
        PC = R32((uint)vector * 4);
        Ciclos += 26;
    }

    void Falta(string nombre)
    {
        string k = $"{nombre} op={Op:X4}";
        NoImplementadas[k] = NoImplementadas.GetValueOrDefault(k) + 1;
        Motivo = $"no implementada: {nombre} op={Op:X4} en {PcInstr:X6}";
        Detenida = true;
        PC = PcInstr;
    }

    bool Privilegio()
    {
        if (Super) return true;
        Excepcion(8, PcInstr);
        return false;
    }

    // ---------------- ejecucion ----------------
    /// <summary>Ejecuta una instruccion (o atiende una interrupcion). Devuelve false si la CPU quedo detenida.</summary>
    public bool Paso()
    {
        if (Detenida) return false;
        if (NivelIrq > 0 && (NivelIrq > ((SR >> 8) & 7) || NivelIrq == 7)) { AtenderIrq(); return true; }
        if (Parada) { Ciclos += 4; return true; }

        PcInstr = PC;
        if ((PC & 1) != 0) return PcImpar();
        var pd = _pd;
        uint o = PC - 0xC00000;
        if (pd != null && o < (uint)pd.Length * 2)
        {
            ref Pd p = ref pd[o >> 1];
            if (p.H != 0)
            {
                Op = p.Op; Pasos++; PC = p.Next;
                if (p.F != 0) _hs![p.F].Run(this, ref p); else Ejecutar(ref p);
                return true;
            }
        }
        Op = F16();
        Pasos++;
        switch (Op >> 12)
        {
            case 0x0: G0(); break;
            case 0x1: Move(1); break;
            case 0x2:
                switch (Op & 0x01F8)
                {
                    case 0x0018: MoveLPostDn(); break;
                    case 0x00C0: MoveLDnPost(); break;
                    case 0x0080: MoveLDnInd(); break;
                    default: Move(4); break;
                }
                break;
            case 0x3: if ((Op & 0x01F8) == 0x0098) MoveWPostInd(); else Move(2); break;
            case 0x4: G4(); break;
            case 0x5: G5(); break;
            case 0x6: G6(); break;
            case 0x7: Moveq(); break;
            case 0x8: G8(); break;
            case 0x9: AddSub(false); break;
            case 0xA: Excepcion(10, PcInstr); break;   // Line A (el programa de sonido lo usa como llamada al sistema)
            case 0xB: GB(); break;
            case 0xC: GC(); break;
            case 0xD: if ((Op & 0x01F8) == 0x0090) AddLIndDn(); else AddSub(true); break;
            case 0xE: GE(); break;
            default: Excepcion(11, PcInstr); break;     // Line F
        }
        return !Detenida;
    }

    /// <summary>true si hubo un acceso al bus (fuera de RAM/ROM directas) desde que se puso en false. Lo usa Correr.</summary>
    public bool TocoBus;

    /// <summary>Paso repetido: al menos una instruccion y despues sigue mientras Ciclos &lt; limite, sin acceso al bus (perifericos),
    /// sin STOP. Mismo resultado que llamar Paso de a una con esos chequeos afuera (ver PlacaOffline.Cuadro). false = detenida.</summary>
    public bool Correr(long limite)
    {
        TocoBus = false;
        var pd = _pd;
        var hs = _hs;
        uint largo = pd == null ? 0u : (uint)pd.Length * 2;
        do
        {
            // Camino rapido de Paso (en linea): sin detencion, sin IRQ pendiente, sin STOP, PC par en la ROM predecodificada.
            uint pc = PC, o = pc - 0xC00000;
            if (o < largo && (pc & 1) == 0 && !Detenida && !Parada && !(NivelIrq > 0 && (NivelIrq > ((SR >> 8) & 7) || NivelIrq == 7)))
            {
                ref Pd p = ref pd![o >> 1];
                if (p.H != 0)
                {
                    PcInstr = pc; Op = p.Op; Pasos++; PC = p.Next;
                    if (p.F != 0) hs![p.F].Run(this, ref p); else Ejecutar(ref p);
                    continue;
                }
            }
            if (!Paso()) return false;
        } while (Ciclos < limite && !TocoBus && !Parada);
        return true;
    }

    // Atajos de las formas mas frecuentes del programa de sonido (rampa de volumen C18F04): mismo orden de accesos, ciclos y
    // banderas que Move / AddSub.
    [MethodImpl(MethodImplOptions.NoInlining)] void MoveLPostDn() { int an = Op & 7; uint a = A[an]; A[an] = a + 4; uint v = R32(a); D[(Op >> 9) & 7] = v; Logico(v, 4); }        // move.l (An)+,Dn
    [MethodImpl(MethodImplOptions.NoInlining)] void MoveLDnPost() { uint v = D[Op & 7]; int an = (Op >> 9) & 7; uint a = A[an]; A[an] = a + 4; Logico(v, 4); W32(a, v); }      // move.l Dn,(An)+
    [MethodImpl(MethodImplOptions.NoInlining)] void MoveLDnInd() { uint v = D[Op & 7]; Logico(v, 4); W32(A[(Op >> 9) & 7], v); }                                               // move.l Dn,(An)
    [MethodImpl(MethodImplOptions.NoInlining)] void AddLIndDn() { int rx = (Op >> 9) & 7; uint v = R32(A[Op & 7]); D[rx] = Suma(D[rx], v, 4, false, true); }                  // add.l (An),Dn
    [MethodImpl(MethodImplOptions.NoInlining)] void MoveWPostInd() { int an = Op & 7; uint a = A[an]; A[an] = a + 2; uint v = R16(a); Logico(v, 2); W16(A[(Op >> 9) & 7], v); } // move.w (An)+,(An)

    // Fuera de Paso (poco frecuentes): Paso queda corto y su entrada es barata en cada instruccion.
    [MethodImpl(MethodImplOptions.NoInlining)]
    void AtenderIrq()
    {
        Parada = false;
        PcInstr = PC;
        ushort viejo = SR;
        int vec = VectorIrq?.Invoke(NivelIrq) ?? -1;
        if (vec < 0) vec = 24 + NivelIrq;
        AlExcepcion?.Invoke(vec, PC);
        PonerSR((ushort)(((SR | 0x2000) & 0x78FF) | (NivelIrq << 8)));
        Push32(PC); Push16(viejo);
        PC = R32((uint)vec * 4);
        Ciclos += 44;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    bool PcImpar() { Motivo = $"PC impar {PC:X6}"; Detenida = true; return false; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Moveq() { if ((Op & 0x100) != 0) Excepcion(4, PcInstr); else { uint v = (uint)(sbyte)Op; D[(Op >> 9) & 7] = v; Logico(v, 4); } }

    static int SzBits(int b) => b == 0 ? 1 : b == 1 ? 2 : b == 2 ? 4 : 0;

    // ---- 0: inmediatos, bits, MOVEP ----
    void G0()
    {
        int modo = (Op >> 3) & 7, reg = Op & 7;
        if ((Op & 0x0100) != 0)
        {
            if (modo == 1) { Movep(); return; }
            Bits(D[(Op >> 9) & 7]);
            return;
        }
        if ((Op & 0x0F00) == 0x0800) { uint n = F16() & 0xFFu; Bits(n); return; }

        int tipo = (Op >> 9) & 7, sz = SzBits((Op >> 6) & 3);
        if (sz == 0 || tipo == 4 || tipo == 7) { Excepcion(4, PcInstr); return; }
        if ((Op & 0x3F) == 0x3C && (tipo == 0 || tipo == 1 || tipo == 5))
        {
            uint im = F16();
            if (sz == 1) // CCR
            {
                uint c = SR & 0x1Fu;
                c = tipo == 0 ? c | im : tipo == 1 ? c & im : c ^ im;
                SR = (ushort)((SR & 0xFF00) | (c & 0x1F));
            }
            else if (sz == 2)
            {
                if (!Privilegio()) return;
                uint s = SR;
                s = tipo == 0 ? s | im : tipo == 1 ? s & im : s ^ im;
                PonerSR((ushort)s);
            }
            else Excepcion(4, PcInstr);
            return;
        }
        uint imm = sz == 4 ? F32() : sz == 2 ? F16() : (uint)(F16() & 0xFF);
        Ea e = Dec(modo, reg, sz);
        if (e.k == K.Ar || e.k == K.Malo || e.k == K.Imm) { Falta("inmediato a EA invalida"); return; }
        uint d = Rd(e, sz), r;
        switch (tipo)
        {
            case 0: r = d | imm; Logico(r, sz); Wr(e, sz, r); break;
            case 1: r = d & imm; Logico(r, sz); Wr(e, sz, r); break;
            case 2: r = Resta(d, imm, sz, false); Wr(e, sz, r); break;
            case 3: r = Suma(d, imm, sz, false, true); Wr(e, sz, r); break;
            case 5: r = d ^ imm; Logico(r, sz); Wr(e, sz, r); break;
            case 6: Resta(d, imm, sz, false, false); break;
        }
    }

    void Bits(uint n)
    {
        int tipo = (Op >> 6) & 3;
        int modo = (Op >> 3) & 7;
        if (modo == 0)
        {
            int r = Op & 7; int b = (int)(n & 31);
            uint m = 1u << b;
            Z = (D[r] & m) == 0;
            if (tipo == 1) D[r] ^= m; else if (tipo == 2) D[r] &= ~m; else if (tipo == 3) D[r] |= m;
            Ciclos += 2;
            return;
        }
        Ea e = DecOp(1);
        if (e.k == K.Malo || e.k == K.Ar) { Falta("bit a EA invalida"); return; }
        uint bm = 1u << (int)(n & 7);
        uint v = Rd(e, 1);
        Z = (v & bm) == 0;
        if (tipo == 0) return;
        if (e.k == K.Imm) { Falta("bit modifica inmediato"); return; }
        v = tipo == 1 ? v ^ bm : tipo == 2 ? v & ~bm : v | bm;
        Wr(e, 1, v);
    }

    void Movep()
    {
        int dn = (Op >> 9) & 7, an = Op & 7, opm = (Op >> 6) & 7;
        uint dir = A[an] + (uint)(short)F16();
        switch (opm)
        {
            case 4: D[dn] = (D[dn] & 0xFFFF0000) | ((uint)R8(dir) << 8) | R8(dir + 2); break;
            case 5: D[dn] = ((uint)R8(dir) << 24) | ((uint)R8(dir + 2) << 16) | ((uint)R8(dir + 4) << 8) | R8(dir + 6); break;
            case 6: W8(dir, D[dn] >> 8); W8(dir + 2, D[dn]); break;
            case 7: W8(dir, D[dn] >> 24); W8(dir + 2, D[dn] >> 16); W8(dir + 4, D[dn] >> 8); W8(dir + 6, D[dn]); break;
        }
    }

    // ---- 1/2/3: MOVE / MOVEA ----
    void Move(int sz)
    {
        Ea s = DecOp(sz);
        if (s.k == K.Malo) { Excepcion(4, PcInstr); return; }
        if (s.k == K.Ar && sz == 1) { Excepcion(4, PcInstr); return; }
        uint v = Rd(s, sz);
        int dm = (Op >> 6) & 7, dr = (Op >> 9) & 7;
        if (dm == 1)
        {
            if (sz == 1) { Excepcion(4, PcInstr); return; }
            A[dr] = Sext(v, sz);
            return;
        }
        Ea d = Dec(dm, dr, sz);
        if (d.k == K.Malo || d.k == K.Imm) { Excepcion(4, PcInstr); return; }
        Logico(v, sz);
        Wr(d, sz, v);
    }

    // ---- 4: miscelanea ----
    uint DirControl()
    {
        Ea e = DecOp(4);
        if (e.k != K.Mem) { Falta("EA de control invalida"); return 0; }
        return e.dir;
    }

    void G4()
    {
        int modo = (Op >> 3) & 7;
        switch (Op)
        {
            case 0x4E70: if (Privilegio()) { Ciclos += 128; } return;  // RESET (perifericos: sin efecto en fase 1)
            case 0x4E71: return;
            case 0x4E72: { if (!Privilegio()) return; uint im = F16(); PonerSR((ushort)im); Parada = true; return; }
            case 0x4E73: { if (!Privilegio()) return; uint s = Pop16(); PC = Pop32(); PonerSR((ushort)s); return; }
            case 0x4E75: PC = Pop32(); return;
            case 0x4E76: if (V) Excepcion(7, PC); return;
            case 0x4E77: { uint c = Pop16(); SR = (ushort)((SR & 0xFF00) | (c & 0x1F)); PC = Pop32(); return; }
            case 0x4AFC: Excepcion(4, PcInstr); return;
        }
        if ((Op & 0xFFF0) == 0x4E40) { Excepcion(32 + (Op & 15), PC); return; }
        if ((Op & 0xFFF8) == 0x4E50) { int r = Op & 7; uint d = (uint)(short)F16(); Push32(A[r]); A[r] = A[7]; A[7] += d; return; }
        if ((Op & 0xFFF8) == 0x4E58) { int r = Op & 7; A[7] = A[r]; A[r] = Pop32(); return; }
        if ((Op & 0xFFF0) == 0x4E60)
        {
            if (!Privilegio()) return;
            if ((Op & 8) == 0) USP = A[Op & 7]; else A[Op & 7] = USP;
            return;
        }
        if ((Op & 0xFFC0) == 0x4E80) { uint d = DirControl(); if (Detenida) return; Push32(PC); PC = d; return; }
        if ((Op & 0xFFC0) == 0x4EC0) { uint d = DirControl(); if (Detenida) return; PC = d; return; }
        if ((Op & 0xF1C0) == 0x41C0) { uint d = DirControl(); if (Detenida) return; A[(Op >> 9) & 7] = d; return; }
        if ((Op & 0xF1C0) == 0x4180)
        {
            Ea e = DecOp(2); short lim = (short)Rd(e, 2); short v = (short)D[(Op >> 9) & 7];
            if (v < 0) { N = true; Excepcion(6, PC); } else if (v > lim) { N = false; Excepcion(6, PC); }
            return;
        }
        if ((Op & 0xFFC0) == 0x40C0) { Ea e = DecOp(2); Wr(e, 2, SR); return; }
        if ((Op & 0xFFC0) == 0x44C0) { Ea e = DecOp(2); uint v = Rd(e, 2); SR = (ushort)((SR & 0xFF00) | (v & 0x1F)); return; }
        if ((Op & 0xFFC0) == 0x46C0) { if (!Privilegio()) return; Ea e = DecOp(2); PonerSR((ushort)Rd(e, 2)); return; }
        if ((Op & 0xFFC0) == 0x4800) { Falta("NBCD"); return; }
        if ((Op & 0xFFF8) == 0x4840) { int r = Op & 7; D[r] = (D[r] >> 16) | (D[r] << 16); Logico(D[r], 4); return; }
        if ((Op & 0xFFC0) == 0x4840) { uint d = DirControl(); if (Detenida) return; Push32(d); return; }
        if ((Op & 0xFFF8) == 0x4880) { int r = Op & 7; uint v = (uint)(sbyte)D[r]; D[r] = (D[r] & 0xFFFF0000) | (v & 0xFFFF); NZ(v, 2); V = C = false; return; }
        if ((Op & 0xFFF8) == 0x48C0) { int r = Op & 7; D[r] = (uint)(short)D[r]; Logico(D[r], 4); return; }
        if ((Op & 0xFB80) == 0x4880) { Movem(); return; }
        if ((Op & 0xFFC0) == 0x4AC0)
        {
            Ea e = DecOp(1); uint v = Rd(e, 1); Logico(v, 1);
            if (e.k == K.Mem || e.k == K.Dr) Wr(e, 1, v | 0x80);
            return;
        }
        int sz = SzBits((Op >> 6) & 3);
        if (sz != 0)
        {
            switch (Op & 0xFF00)
            {
                case 0x4000: { Ea e = DecOp(sz); uint r = Resta(0, Rd(e, sz), sz, true); Wr(e, sz, r); return; }
                case 0x4200: { Ea e = DecOp(sz); if (e.k == K.Mem) Rd(e, sz); Wr(e, sz, 0); Logico(0, sz); return; }
                case 0x4400: { Ea e = DecOp(sz); uint r = Resta(0, Rd(e, sz), sz, false); Wr(e, sz, r); return; }
                case 0x4600: { Ea e = DecOp(sz); uint r = ~Rd(e, sz) & Mask(sz); Logico(r, sz); Wr(e, sz, r); return; }
                case 0x4A00: { Ea e = DecOp(sz); Logico(Rd(e, sz), sz); return; }
            }
        }
        _ = modo;
        Excepcion(4, PcInstr);
    }

    void Movem()
    {
        bool aMem = (Op & 0x0400) == 0;
        int sz = (Op & 0x40) != 0 ? 4 : 2;
        ushort lista = F16();
        int modo = (Op >> 3) & 7, reg = Op & 7;
        if (aMem && modo == 4)
        {
            uint a = A[reg];
            for (int i = 0; i < 16; i++)
            {
                if ((lista & (1 << i)) == 0) continue;
                int rr = 15 - i;
                uint v = rr < 8 ? D[rr] : A[rr - 8];
                a -= (uint)sz; WMem(a, sz, v);
            }
            A[reg] = a;
            return;
        }
        uint dir;
        if (!aMem && modo == 3) dir = A[reg];
        else
        {
            Ea e = Dec(modo, reg, sz);
            if (e.k != K.Mem || modo == 3 || modo == 4) { Falta("MOVEM EA invalida"); return; }
            dir = e.dir;
        }
        for (int i = 0; i < 16; i++)
        {
            if ((lista & (1 << i)) == 0) continue;
            if (aMem)
            {
                uint v = i < 8 ? D[i] : A[i - 8];
                WMem(dir, sz, v);
            }
            else
            {
                uint v = Sext(RMem(dir, sz), sz);
                if (i < 8) D[i] = v; else A[i - 8] = v;
            }
            dir += (uint)sz;
        }
        if (!aMem && modo == 3) A[reg] = dir;
    }

    // ---- 5: ADDQ/SUBQ/Scc/DBcc ----
    void G5()
    {
        int modo = (Op >> 3) & 7;
        if ((Op & 0xC0) == 0xC0)
        {
            int cc = (Op >> 8) & 15;
            if (modo == 1)
            {
                uint b = PC; short disp = (short)F16();
                if (!Cond(cc))
                {
                    int r = Op & 7; ushort w = (ushort)(D[r] - 1);
                    D[r] = (D[r] & 0xFFFF0000) | w;
                    if (w != 0xFFFF) PC = b + (uint)disp;
                }
                Ciclos += 2;
                return;
            }
            Ea e = DecOp(1);
            if (e.k == K.Mem) Rd(e, 1);
            Wr(e, 1, Cond(cc) ? 0xFFu : 0u);
            return;
        }
        int sz = SzBits((Op >> 6) & 3);
        uint q = (uint)((Op >> 9) & 7); if (q == 0) q = 8;
        bool resta = (Op & 0x100) != 0;
        if (modo == 1)
        {
            int r = Op & 7;
            A[r] = resta ? A[r] - q : A[r] + q;
            return;
        }
        Ea d = DecOp(sz);
        uint v = Rd(d, sz);
        uint res = resta ? Resta(v, q, sz, false) : Suma(v, q, sz, false, true);
        Wr(d, sz, res);
    }

    // ---- 6: Bcc/BRA/BSR ----
    void G6()
    {
        uint b = PC;
        int disp = (sbyte)(Op & 0xFF);
        if ((Op & 0xFF) == 0) disp = (short)F16();
        int cc = (Op >> 8) & 15;
        if (cc == 1) { Push32(PC); PC = b + (uint)disp; return; }
        if (Cond(cc)) { PC = b + (uint)disp; Ciclos += 2; }
    }

    // ---- 8: OR/DIVU/DIVS/SBCD ----
    void G8()
    {
        int dn = (Op >> 9) & 7;
        if ((Op & 0x1C0) == 0xC0 || (Op & 0x1C0) == 0x1C0)
        {
            bool signo = (Op & 0x100) != 0;
            Ea e = DecOp(2); uint s = Rd(e, 2);
            if (s == 0) { Excepcion(5, PC); return; }
            Ciclos += signo ? 150 : 130;
            if (signo)
            {
                int dv = (int)D[dn], sv = (short)s;
                long q = (long)dv / sv, r = (long)dv % sv;
                if (q > short.MaxValue || q < short.MinValue) { V = true; N = true; C = false; return; }
                D[dn] = ((uint)(ushort)(short)r << 16) | (ushort)(short)q;
                NZ((uint)q, 2); V = C = false;
            }
            else
            {
                uint q = D[dn] / s, r = D[dn] % s;
                if (q > 0xFFFF) { V = true; N = true; C = false; return; }
                D[dn] = (r << 16) | q;
                NZ(q, 2); V = C = false;
            }
            return;
        }
        if ((Op & 0x1F0) == 0x100) { Falta("SBCD"); return; }
        LogicoReg((a, b) => a | b);
    }

    void LogicoReg(Func<uint, uint, uint> f)
    {
        int dn = (Op >> 9) & 7, sz = SzBits((Op >> 6) & 3);
        Ea e = DecOp(sz);
        if ((Op & 0x100) == 0)
        {
            uint r = f(D[dn], Rd(e, sz)) & Mask(sz);
            Logico(r, sz);
            D[dn] = (D[dn] & ~Mask(sz)) | r;
        }
        else
        {
            uint r = f(Rd(e, sz), D[dn]) & Mask(sz);
            Logico(r, sz);
            Wr(e, sz, r);
        }
    }

    // ---- 9/D: SUB/ADD/SUBA/ADDA/SUBX/ADDX ----
    void AddSub(bool suma)
    {
        int rx = (Op >> 9) & 7;
        if ((Op & 0xC0) == 0xC0)
        {
            int sz = (Op & 0x100) != 0 ? 4 : 2;
            Ea e = DecOp(sz); uint s = Sext(Rd(e, sz), sz);
            A[rx] = suma ? A[rx] + s : A[rx] - s;
            return;
        }
        int z = SzBits((Op >> 6) & 3);
        if ((Op & 0x130) == 0x100)
        {
            int ry = Op & 7;
            if ((Op & 8) == 0)
            {
                uint r = suma ? Suma(D[rx], D[ry], z, true, true) : Resta(D[rx], D[ry], z, true);
                D[rx] = (D[rx] & ~Mask(z)) | r;
            }
            else
            {
                uint inc = (uint)z;
                A[ry] -= (ry == 7 && z == 1) ? 2 : inc; uint s = RMem(A[ry], z);
                A[rx] -= (rx == 7 && z == 1) ? 2 : inc; uint d = RMem(A[rx], z);
                uint r = suma ? Suma(d, s, z, true, true) : Resta(d, s, z, true);
                WMem(A[rx], z, r);
            }
            return;
        }
        Ea ea = DecOp(z);
        if ((Op & 0x100) == 0)
        {
            uint s = Rd(ea, z);
            uint r = suma ? Suma(D[rx], s, z, false, true) : Resta(D[rx], s, z, false);
            D[rx] = (D[rx] & ~Mask(z)) | r;
        }
        else
        {
            uint d = Rd(ea, z);
            uint r = suma ? Suma(d, D[rx], z, false, true) : Resta(d, D[rx], z, false);
            Wr(ea, z, r);
        }
    }

    // ---- B: CMP/CMPA/CMPM/EOR ----
    void GB()
    {
        int rx = (Op >> 9) & 7;
        if ((Op & 0xC0) == 0xC0)
        {
            int sz = (Op & 0x100) != 0 ? 4 : 2;
            Ea e = DecOp(sz); uint s = Sext(Rd(e, sz), sz);
            Resta(A[rx], s, 4, false, false);
            return;
        }
        int z = SzBits((Op >> 6) & 3);
        if ((Op & 0x100) == 0) { Ea e = DecOp(z); Resta(D[rx], Rd(e, z), z, false, false); return; }
        if ((Op & 0x38) == 0x08)
        {
            int ry = Op & 7;
            uint s = RMem(A[ry], z); A[ry] += (ry == 7 && z == 1) ? 2u : (uint)z;
            uint d = RMem(A[rx], z); A[rx] += (rx == 7 && z == 1) ? 2u : (uint)z;
            Resta(d, s, z, false, false);
            return;
        }
        LogicoReg((a, b) => a ^ b);
    }

    // ---- C: AND/MULU/MULS/ABCD/EXG ----
    void GC()
    {
        int rx = (Op >> 9) & 7, ry = Op & 7;
        if ((Op & 0x1C0) == 0xC0) { Ea e = DecOp(2); uint r = (D[rx] & 0xFFFF) * Rd(e, 2); D[rx] = r; Logico(r, 4); Ciclos += 66; return; }
        if ((Op & 0x1C0) == 0x1C0) { Ea e = DecOp(2); uint r = (uint)((short)D[rx] * (short)Rd(e, 2)); D[rx] = r; Logico(r, 4); Ciclos += 66; return; }
        if ((Op & 0x1F0) == 0x100) { Falta("ABCD"); return; }
        if ((Op & 0x1F8) == 0x140) { (D[rx], D[ry]) = (D[ry], D[rx]); return; }
        if ((Op & 0x1F8) == 0x148) { (A[rx], A[ry]) = (A[ry], A[rx]); return; }
        if ((Op & 0x1F8) == 0x188) { (D[rx], A[ry]) = (A[ry], D[rx]); return; }
        LogicoReg((a, b) => a & b);
    }

    // ---- E: desplazamientos y rotaciones ----
    uint Desplazar(int tipo, bool izq, uint v, int cuenta, int sz)
    {
        uint m = Mask(sz), b = Msb(sz);
        v &= m;
        bool c = false, vf = false, x = X;
        for (int i = 0; i < cuenta; i++)
        {
            switch (tipo)
            {
                case 0:
                    if (izq) { c = (v & b) != 0; v = (v << 1) & m; if (((v & b) != 0) != c) vf = true; }
                    else { c = (v & 1) != 0; v = (v >> 1) | (v & b); }
                    break;
                case 1:
                    if (izq) { c = (v & b) != 0; v = (v << 1) & m; } else { c = (v & 1) != 0; v >>= 1; }
                    break;
                case 2:
                    if (izq) { c = (v & b) != 0; v = ((v << 1) | (x ? 1u : 0u)) & m; } else { c = (v & 1) != 0; v = (v >> 1) | (x ? b : 0); }
                    x = c;
                    break;
                default:
                    if (izq) { c = (v & b) != 0; v = ((v << 1) | (c ? 1u : 0u)) & m; } else { c = (v & 1) != 0; v = (v >> 1) | (c ? b : 0); }
                    break;
            }
        }
        Ciclos += 2 * cuenta;
        NZ(v, sz);
        V = vf;
        if (cuenta == 0) C = tipo == 2 && X;
        else { C = c; if (tipo != 3) X = c; }
        return v;
    }

    void GE()
    {
        bool izq = (Op & 0x100) != 0;
        if ((Op & 0xC0) == 0xC0)
        {
            if ((Op & 0x0800) != 0) { Falta("desplazamiento memoria invalido"); return; }
            Ea e = DecOp(2);
            uint r = Desplazar((Op >> 9) & 3, izq, Rd(e, 2), 1, 2);
            Wr(e, 2, r);
            return;
        }
        int sz = SzBits((Op >> 6) & 3), reg = Op & 7, q = (Op >> 9) & 7;
        int cuenta = (Op & 0x20) != 0 ? (int)(D[q] & 63) : (q == 0 ? 8 : q);
        uint res = Desplazar((Op >> 3) & 3, izq, D[reg], cuenta, sz);
        D[reg] = (D[reg] & ~Mask(sz)) | res;
    }

    // ================= instrucciones predecodificadas (solo programa en ROM, RomDirecta) =================
    // Tabla por direccion de palabra de la ROM (C00000 + 2*i), construida una vez por arreglo de ROM y compartida entre CPUs/hilos
    // (solo lectura: la ROM no se escribe, no hace falta invalidar). Cada entrada guarda el manejador, tamano, modos de
    // direccionamiento con registro, desplazamientos / direcciones absolutas / inmediatos ya leidos, el PC siguiente y los ciclos de
    // busqueda (4 por palabra, +2 indice / -(An)) que el camino viejo suma antes de cada acceso: los perifericos (ES5505, DUART)
    // ven el mismo Ciclos en cada acceso. H = 0: forma no cubierta (o que puede fallar / excepcion) -> camino viejo, sin cambios.
    // PC en RAM u otra zona: camino viejo.
    struct Pd
    {
        public uint Next, V, V2, I;               // PC siguiente; valor EA 1 / EA 2 (desplazamiento, dir. absoluta, palabra de indice, inmediato); inmediato / destino
        public ushort Op;
        public byte H, Sz, K, R, St, K2, R2, St2, Cyc, Cyc2, X, Y;
        public ushort F;                          // manejador especializado (_hs[F]); 0 = Ejecutar (switch por H)
    }

    const byte EDn = 0, EAn = 1, EInd = 2, EPost = 3, EPre = 4, ED16 = 5, EIdx = 6, EAbs = 7, EImm = 8;
    const byte HMove = 1, HMovea = 2, HMoveq = 3, HAluDn = 4, HRmwDn = 5, HRmwImm = 6, HAddaSubaCmpa = 7, HAddqA = 8,
               HBcc = 10, HBsr = 12, HDbcc = 13, HScc = 14, HRts = 15, HNop = 16, HRte = 17, HJsr = 18, HJmp = 19, HLea = 20, HPea = 21,
               HSwap = 22, HExtW = 23, HExtL = 24, HClr = 25, HNegNot = 26, HTst = 27, HMul = 28, HExg = 29, HShiftReg = 30,
               HBits = 31, HShiftMem = 34;
    // Operaciones de HAluDn / HRmw*: mismos numeros que el 'tipo' de los inmediatos del grupo 0.
    const byte OOr = 0, OAnd = 1, OSub = 2, OAdd = 3, OEor = 5, OCmp = 6;

    Pd[]? _pd;
    static readonly ConditionalWeakTable<byte[], Pd[]> _tablas = new();

    static Pd[] Predecodificada(byte[] rom)
    {
        lock (_tablas)
        {
            if (!_tablas.TryGetValue(rom, out var t))
            {
                t = new Pd[rom.Length / 2];
                if (_hs == null) LlenarEspecializados();
                for (int i = 0; i < t.Length; i++) { t[i] = Decodificar(rom, 2 * i); t[i].F = Especializado(ref t[i]); }
                _tablas.Add(rom, t);
            }
            return t;
        }
    }

    static bool Ext(byte[] rom, ref int pos, out uint w)
    {
        if (pos + 1 >= rom.Length) { w = 0; return false; }
        w = (uint)(rom[pos] << 8 | rom[pos + 1]); pos += 2; return true;
    }

    /// <summary>Mismo recorrido que Dec: lee las palabras de extension en orden y suma los mismos ciclos. false = modo no cubierto.</summary>
    static bool DecEa(byte[] rom, ref int pos, int modo, int reg, int sz, out byte k, out uint v, out byte st, out int cyc)
    {
        k = 0; v = 0; st = 0; cyc = 0;
        uint w, w2;
        switch (modo)
        {
            case 0: k = EDn; return true;
            case 1: k = EAn; return true;
            case 2: k = EInd; return true;
            case 3: k = EPost; st = (byte)(sz == 1 && reg == 7 ? 2 : sz); return true;
            case 4: k = EPre; st = (byte)(sz == 1 && reg == 7 ? 2 : sz); cyc = 2; return true;
            case 5: if (!Ext(rom, ref pos, out w)) return false; k = ED16; v = (uint)(short)w; cyc = 4; return true;
            case 6: if (!Ext(rom, ref pos, out w)) return false; k = EIdx; v = w; cyc = 6; return true;
        }
        switch (reg)
        {
            case 0: if (!Ext(rom, ref pos, out w)) return false; k = EAbs; v = (uint)(short)w; cyc = 4; return true;
            case 1: if (!Ext(rom, ref pos, out w) || !Ext(rom, ref pos, out w2)) return false; k = EAbs; v = w << 16 | w2; cyc = 8; return true;
            case 2: { uint b = 0xC00000u + (uint)pos; if (!Ext(rom, ref pos, out w)) return false; k = EAbs; v = b + (uint)(short)w; cyc = 4; return true; }
            case 4:
                if (sz == 4) { if (!Ext(rom, ref pos, out w) || !Ext(rom, ref pos, out w2)) return false; v = w << 16 | w2; cyc = 8; }
                else { if (!Ext(rom, ref pos, out w)) return false; v = sz == 2 ? w : w & 0xFF; cyc = 4; }
                k = EImm; return true;
            default: return false;                 // (d8,PC,Xn) y modos invalidos: camino viejo
        }
    }

    static bool EsMem(byte k) => k >= EInd && k <= EAbs;
    static bool EsControl(byte k) => k == EInd || k == ED16 || k == EIdx || k == EAbs;

    /// <summary>Recorre la misma logica de seleccion que Paso / G0..GE. Devuelve H = 0 para todo lo no cubierto.</summary>
    static Pd Decodificar(byte[] rom, int pos0)
    {
        Pd p = default;
        int pos = pos0;
        if (!Ext(rom, ref pos, out uint opw)) return default;
        int op = (int)opw;
        p.Op = (ushort)op;
        int modo = (op >> 3) & 7, reg = op & 7, rx = (op >> 9) & 7;
        byte k; uint v; byte st; int cyc;
        bool ok = false;

        // EA unica en (K, R, V, St), Cyc = 4 (opcode) + palabras previas + EA
        bool Una(int sz, int previas)
        {
            if (!DecEa(rom, ref pos, modo, reg, sz, out k, out v, out st, out cyc)) return false;
            p.K = k; p.R = (byte)reg; p.V = v; p.St = st; p.Cyc = (byte)(4 + previas + cyc); p.Sz = (byte)sz;
            return true;
        }

        switch (op >> 12)
        {
            case 0x0:
                if ((op & 0x0100) != 0)
                {
                    if (modo == 1) break;                                  // MOVEP
                    int tipoB = (op >> 6) & 3;
                    if (modo == 0) { p.H = HBits; p.X = (byte)tipoB; p.Y = 1; p.R2 = (byte)rx; p.R = (byte)reg; p.K = EDn; p.Cyc = 4; ok = true; break; }
                    if (!Una(1, 0) || p.K == EAn || (p.K == EImm && tipoB != 0)) break;
                    p.H = HBits; p.X = (byte)tipoB; p.Y = 1; p.R2 = (byte)rx; ok = true; break;
                }
                if ((op & 0x0F00) == 0x0800)
                {
                    if (!Ext(rom, ref pos, out uint nb)) break;
                    int tipoB = (op >> 6) & 3;
                    p.I = nb & 0xFF;
                    if (modo == 0) { p.H = HBits; p.X = (byte)tipoB; p.Y = 0; p.R = (byte)reg; p.K = EDn; p.Cyc = 8; ok = true; break; }
                    if (!Una(1, 4) || p.K == EAn || (p.K == EImm && tipoB != 0)) break;
                    p.H = HBits; p.X = (byte)tipoB; p.Y = 0; ok = true; break;
                }
                {
                    int tipo = (op >> 9) & 7, sz = SzBits((op >> 6) & 3);
                    if (sz == 0 || tipo == 4 || tipo == 7) break;
                    if ((op & 0x3F) == 0x3C && (tipo == 0 || tipo == 1 || tipo == 5)) break;   // a CCR / SR
                    uint imm, w2; int ci;
                    if (sz == 4) { if (!Ext(rom, ref pos, out imm) || !Ext(rom, ref pos, out w2)) break; imm = imm << 16 | w2; ci = 8; }
                    else { if (!Ext(rom, ref pos, out imm)) break; if (sz == 1) imm &= 0xFF; ci = 4; }
                    if (!Una(sz, ci) || p.K == EAn || p.K == EImm) break;
                    p.H = HRmwImm; p.I = imm; p.X = (byte)tipo; ok = true;
                }
                break;

            case 0x1: case 0x2: case 0x3:
            {
                int sz = (op >> 12) == 1 ? 1 : (op >> 12) == 2 ? 4 : 2;
                if (!Una(sz, 0) || (p.K == EAn && sz == 1)) break;
                int dm = (op >> 6) & 7;
                if (dm == 1) { if (sz == 1) break; p.H = HMovea; p.R2 = (byte)rx; ok = true; break; }
                if (!DecEa(rom, ref pos, dm, rx, sz, out k, out v, out st, out cyc) || k == EImm) break;
                p.H = HMove; p.K2 = k; p.R2 = (byte)rx; p.V2 = v; p.St2 = st; p.Cyc2 = (byte)cyc; ok = true;
                break;
            }

            case 0x4:
                switch (op)
                {
                    case 0x4E71: p.H = HNop; p.Cyc = 4; ok = true; break;
                    case 0x4E73: p.H = HRte; p.Cyc = 4; ok = true; break;
                    case 0x4E75: p.H = HRts; p.Cyc = 4; ok = true; break;
                }
                if (ok) break;
                if (op == 0x4E70 || op == 0x4E72 || op == 0x4E76 || op == 0x4E77 || op == 0x4AFC) break;
                if ((op & 0xFFF0) == 0x4E40 || (op & 0xFFF8) == 0x4E50 || (op & 0xFFF8) == 0x4E58 || (op & 0xFFF0) == 0x4E60) break;
                if ((op & 0xFFC0) == 0x4E80 || (op & 0xFFC0) == 0x4EC0 || (op & 0xF1C0) == 0x41C0)
                {
                    if (!Una(4, 0) || !EsControl(p.K)) break;
                    p.H = (op & 0xFFC0) == 0x4E80 ? HJsr : (op & 0xFFC0) == 0x4EC0 ? HJmp : HLea;
                    p.R2 = (byte)rx; ok = true; break;
                }
                if ((op & 0xF1C0) == 0x4180) break;                        // CHK
                if ((op & 0xFFC0) == 0x40C0 || (op & 0xFFC0) == 0x44C0 || (op & 0xFFC0) == 0x46C0 || (op & 0xFFC0) == 0x4800) break;
                if ((op & 0xFFF8) == 0x4840) { p.H = HSwap; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                if ((op & 0xFFC0) == 0x4840) { if (!Una(4, 0) || !EsControl(p.K)) break; p.H = HPea; ok = true; break; }
                if ((op & 0xFFF8) == 0x4880) { p.H = HExtW; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                if ((op & 0xFFF8) == 0x48C0) { p.H = HExtL; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                if ((op & 0xFB80) == 0x4880) break;                        // MOVEM
                if ((op & 0xFFC0) == 0x4AC0) break;                        // TAS
                {
                    int sz = SzBits((op >> 6) & 3);
                    if (sz == 0) break;
                    switch (op & 0xFF00)
                    {
                        case 0x4000: case 0x4400: case 0x4600:
                            if (!Una(sz, 0) || p.K == EImm) break;
                            p.H = HNegNot; p.X = (byte)((op & 0xFF00) == 0x4000 ? 0 : (op & 0xFF00) == 0x4400 ? 1 : 2); ok = true; break;
                        case 0x4200: if (!Una(sz, 0) || p.K == EImm) break; p.H = HClr; ok = true; break;
                        case 0x4A00: if (!Una(sz, 0)) break; p.H = HTst; ok = true; break;
                    }
                }
                break;

            case 0x5:
                if ((op & 0xC0) == 0xC0)
                {
                    int cc = (op >> 8) & 15;
                    if (modo == 1)
                    {
                        if (!Ext(rom, ref pos, out uint d)) break;
                        p.H = HDbcc; p.X = (byte)cc; p.R = (byte)reg; p.V = 0xC00000u + (uint)pos0 + 2 + (uint)(short)d; p.Cyc = 10; ok = true; break;
                    }
                    if (!Una(1, 0) || p.K == EImm) break;
                    p.H = HScc; p.X = (byte)cc; ok = true; break;
                }
                {
                    int sz = SzBits((op >> 6) & 3);
                    uint q = (uint)rx; if (q == 0) q = 8;
                    bool resta = (op & 0x100) != 0;
                    if (modo == 1) { p.H = HAddqA; p.R = (byte)reg; p.I = q; p.X = (byte)(resta ? 1 : 0); p.Cyc = 4; ok = true; break; }
                    if (!Una(sz, 0) || p.K == EImm) break;
                    p.H = HRmwImm; p.I = q; p.X = resta ? OSub : OAdd; ok = true;
                }
                break;

            case 0x6:
            {
                uint b = 0xC00000u + (uint)pos0 + 2;
                int disp = (sbyte)(op & 0xFF);
                if ((op & 0xFF) == 0) { if (!Ext(rom, ref pos, out uint d)) break; disp = (short)d; p.Cyc = 8; } else p.Cyc = 4;
                int cc = (op >> 8) & 15;
                p.V = b + (uint)disp; p.X = (byte)cc; p.H = cc == 1 ? HBsr : HBcc; ok = true;
                break;
            }

            case 0x7:
                if ((op & 0x100) != 0) break;
                p.H = HMoveq; p.R2 = (byte)rx; p.I = (uint)(sbyte)op; p.Cyc = 4; ok = true; break;

            case 0x8: case 0xC:
            {
                bool esC = (op >> 12) == 0xC;
                if ((op & 0x1C0) == 0xC0 || (op & 0x1C0) == 0x1C0)
                {
                    if (!esC) break;                                       // DIVU / DIVS
                    if (!Una(2, 0)) break;
                    p.H = HMul; p.X = (byte)((op & 0x1C0) == 0x1C0 ? 1 : 0); p.R2 = (byte)rx; ok = true; break;
                }
                if ((op & 0x1F0) == 0x100) break;                          // SBCD / ABCD
                if (esC)
                {
                    if ((op & 0x1F8) == 0x140) { p.H = HExg; p.X = 0; p.R2 = (byte)rx; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                    if ((op & 0x1F8) == 0x148) { p.H = HExg; p.X = 1; p.R2 = (byte)rx; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                    if ((op & 0x1F8) == 0x188) { p.H = HExg; p.X = 2; p.R2 = (byte)rx; p.R = (byte)reg; p.Cyc = 4; ok = true; break; }
                }
                int szl = SzBits((op >> 6) & 3);
                if (!Una(szl, 0)) break;
                p.X = esC ? OAnd : OOr; p.R2 = (byte)rx;
                if ((op & 0x100) == 0) { p.H = HAluDn; ok = true; break; }
                if (p.K == EImm) break;
                p.H = HRmwDn; ok = true; break;
            }

            case 0x9: case 0xD:
            {
                bool suma = (op >> 12) == 0xD;
                if ((op & 0xC0) == 0xC0)
                {
                    int sza = (op & 0x100) != 0 ? 4 : 2;
                    if (!Una(sza, 0)) break;
                    p.H = HAddaSubaCmpa; p.X = (byte)(suma ? 0 : 1); p.R2 = (byte)rx; ok = true; break;
                }
                if ((op & 0x130) == 0x100) break;                          // ADDX / SUBX
                int z = SzBits((op >> 6) & 3);
                if (!Una(z, 0)) break;
                p.X = suma ? OAdd : OSub; p.R2 = (byte)rx;
                if ((op & 0x100) == 0) { p.H = HAluDn; ok = true; break; }
                if (p.K == EImm) break;
                p.H = HRmwDn; ok = true; break;
            }

            case 0xB:
            {
                if ((op & 0xC0) == 0xC0)
                {
                    int sza = (op & 0x100) != 0 ? 4 : 2;
                    if (!Una(sza, 0)) break;
                    p.H = HAddaSubaCmpa; p.X = 2; p.R2 = (byte)rx; ok = true; break;
                }
                int z = SzBits((op >> 6) & 3);
                if ((op & 0x100) == 0) { if (!Una(z, 0)) break; p.H = HAluDn; p.X = OCmp; p.R2 = (byte)rx; ok = true; break; }
                if ((op & 0x38) == 0x08) break;                            // CMPM
                if (!Una(z, 0) || p.K == EImm) break;
                p.H = HRmwDn; p.X = OEor; p.R2 = (byte)rx; ok = true; break;
            }

            case 0xE:
                if ((op & 0xC0) == 0xC0)
                {
                    if ((op & 0x0800) != 0) break;
                    if (!Una(2, 0) || p.K == EImm) break;
                    p.H = HShiftMem; p.X = (byte)((op >> 9) & 3); p.Y = (byte)((op & 0x100) != 0 ? 1 : 0); ok = true; break;
                }
                p.H = HShiftReg; p.Sz = (byte)SzBits((op >> 6) & 3); p.R = (byte)reg; p.R2 = (byte)rx;
                p.X = (byte)((op >> 3) & 3); p.Y = (byte)(((op & 0x100) != 0 ? 1 : 0) | ((op & 0x20) != 0 ? 2 : 0)); p.Cyc = 4; ok = true;
                break;
        }
        if (!ok) return default;
        p.Next = 0xC00000u + (uint)pos;
        return p;
    }

    // ---- ejecucion de una entrada (PC ya vale Next; Ciclos se suma en los mismos puntos que el camino viejo) ----
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    uint DirEa(byte k, int r, uint v, int st)
    {
        switch (k)
        {
            case EInd: return A[r];
            case EPost: { uint a = A[r]; A[r] = a + (uint)st; return a; }
            case EPre: return A[r] -= (uint)st;
            case ED16: return A[r] + v;
            case EIdx:
            {
                int rn = (int)(v >> 12) & 7;
                uint x = (v & 0x8000) != 0 ? A[rn] : D[rn];
                if ((v & 0x0800) == 0) x = (uint)(short)x;
                return A[r] + x + (uint)(sbyte)(v & 0xFF);
            }
            default: return v;
        }
    }

    /// <summary>Lee el operando de la EA 1; a = direccion si es memoria.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    uint LeerEa(ref Pd p, int sz, out uint a)
    {
        a = 0;
        switch (p.K)
        {
            case EDn: return D[p.R] & Mask(sz);
            case EAn: return A[p.R] & Mask(sz);
            case EImm: return p.V;
        }
        a = DirEa(p.K, p.R, p.V, p.St);
        return RMem(a, sz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void EscribirEa(byte k, int r, uint a, int sz, uint v)
    {
        if (k == EDn) { uint m = Mask(sz); D[r] = (D[r] & ~m) | (v & m); }
        else if (k == EAn) A[r] = v;
        else WMem(a, sz, v);
    }

    // Un metodo por manejador (NoInlining): cada uno se compila con su propio presupuesto de inlining (helpers de EA, banderas y
    // bus quedan en linea); un switch unico con todo adentro dejaba Logico / LeerEa / Mask como llamadas.
    void Ejecutar(ref Pd p)
    {
        switch (p.H)
        {
            case HMove: XMove(ref p); return;
            case HMovea: XMovea(ref p); return;
            case HMoveq: { Ciclos += 4; uint v = p.I; D[p.R2] = v; Logico(v, 4); return; }
            case HAluDn: XAluDn(ref p); return;
            case HRmwDn: Rmw(ref p, D[p.R2]); return;
            case HRmwImm: Rmw(ref p, p.I); return;
            case HAddaSubaCmpa: XAdda(ref p); return;
            case HAddqA: Ciclos += 4; if (p.X != 0) A[p.R] -= p.I; else A[p.R] += p.I; return;
            case HBcc: Ciclos += p.Cyc; if (Cond(p.X)) { PC = p.V; Ciclos += 2; } return;
            case HBsr: XBsr(ref p); return;
            case HDbcc: XDbcc(ref p); return;
            case HScc: XScc(ref p); return;
            case HRts: XRts(); return;
            case HNop: Ciclos += 4; return;
            case HRte: XRte(); return;
            case HJsr: XJsr(ref p); return;
            case HJmp: Ciclos += p.Cyc; PC = DirEa(p.K, p.R, p.V, p.St); return;
            case HLea: Ciclos += p.Cyc; A[p.R2] = DirEa(p.K, p.R, p.V, p.St); return;
            case HPea: XPea(ref p); return;
            case HSwap: { Ciclos += 4; int r = p.R; D[r] = (D[r] >> 16) | (D[r] << 16); Logico(D[r], 4); return; }
            case HExtW: XExtW(ref p); return;
            case HExtL: { Ciclos += 4; int r = p.R; D[r] = (uint)(short)D[r]; Logico(D[r], 4); return; }
            case HClr: XClr(ref p); return;
            case HNegNot: XNegNot(ref p); return;
            case HTst: XTst(ref p); return;
            case HMul: XMul(ref p); return;
            case HExg: XExg(ref p); return;
            case HShiftReg: XShiftReg(ref p); return;
            case HShiftMem: XShiftMem(ref p); return;
            case HBits: XBits(ref p); return;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void XMove(ref Pd p)
    {
        int sz = p.Sz;
        Ciclos += p.Cyc;
        uint v = LeerEa(ref p, sz, out _);
        Ciclos += p.Cyc2;
        if (p.K2 == EDn) { Logico(v, sz); uint m = Mask(sz); D[p.R2] = (D[p.R2] & ~m) | (v & m); return; }
        uint a = DirEa(p.K2, p.R2, p.V2, p.St2);
        Logico(v, sz);
        WMem(a, sz, v);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XMovea(ref Pd p) { int sz = p.Sz; Ciclos += p.Cyc; uint v = LeerEa(ref p, sz, out _); A[p.R2] = Sext(v, sz); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XAluDn(ref Pd p)
    {
        int sz = p.Sz, rx = p.R2;
        Ciclos += p.Cyc;
        uint s = LeerEa(ref p, sz, out _), r;
        uint m = Mask(sz);
        switch (p.X)
        {
            case OOr: r = (D[rx] | s) & m; Logico(r, sz); break;
            case OAnd: r = (D[rx] & s) & m; Logico(r, sz); break;
            case OSub: r = Resta(D[rx], s, sz, false); break;
            case OAdd: r = Suma(D[rx], s, sz, false, true); break;
            default: Resta(D[rx], s, sz, false, false); return;   // CMP
        }
        D[rx] = (D[rx] & ~m) | r;
    }
    /// <summary>d op s para HRmw* (Wr al destino salvo CMP), como G0 / LogicoReg / AddSub / G5.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    void Rmw(ref Pd p, uint s)
    {
        int sz = p.Sz;
        Ciclos += p.Cyc;
        uint d = LeerEa(ref p, sz, out uint a), r;
        switch (p.X)
        {
            case OOr: r = (d | s) & Mask(sz); Logico(r, sz); break;
            case OAnd: r = (d & s) & Mask(sz); Logico(r, sz); break;
            case OEor: r = (d ^ s) & Mask(sz); Logico(r, sz); break;
            case OSub: r = Resta(d, s, sz, false); break;
            case OAdd: r = Suma(d, s, sz, false, true); break;
            default: Resta(d, s, sz, false, false); return;  // CMP
        }
        EscribirEa(p.K, p.R, a, sz, r);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XAdda(ref Pd p)
    {
        int sz = p.Sz, rx = p.R2;
        Ciclos += p.Cyc;
        uint s = Sext(LeerEa(ref p, sz, out _), sz);
        if (p.X == 0) A[rx] += s; else if (p.X == 1) A[rx] -= s; else Resta(A[rx], s, 4, false, false);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XBsr(ref Pd p) { Ciclos += p.Cyc; Push32(PC); PC = p.V; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XDbcc(ref Pd p)
    {
        Ciclos += p.Cyc;
        if (!Cond(p.X))
        {
            int r = p.R; ushort w = (ushort)(D[r] - 1);
            D[r] = (D[r] & 0xFFFF0000) | w;
            if (w != 0xFFFF) PC = p.V;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XScc(ref Pd p)
    {
        Ciclos += p.Cyc;
        uint a = 0;
        if (EsMem(p.K)) { a = DirEa(p.K, p.R, p.V, p.St); RMem(a, 1); }
        EscribirEa(p.K, p.R, a, 1, Cond(p.X) ? 0xFFu : 0u);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XRts() { Ciclos += 4; PC = Pop32(); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XRte()
    {
        Ciclos += 4;
        if (!Privilegio()) return;
        uint s = Pop16(); PC = Pop32(); PonerSR((ushort)s);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XJsr(ref Pd p) { Ciclos += p.Cyc; uint d = DirEa(p.K, p.R, p.V, p.St); Push32(PC); PC = d; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XPea(ref Pd p) { Ciclos += p.Cyc; uint d = DirEa(p.K, p.R, p.V, p.St); Push32(d); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XExtW(ref Pd p) { Ciclos += 4; int r = p.R; uint v = (uint)(sbyte)D[r]; D[r] = (D[r] & 0xFFFF0000) | (v & 0xFFFF); NZ(v, 2); V = C = false; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XClr(ref Pd p)
    {
        int sz = p.Sz;
        Ciclos += p.Cyc;
        uint a = 0;
        if (EsMem(p.K)) { a = DirEa(p.K, p.R, p.V, p.St); RMem(a, sz); }
        EscribirEa(p.K, p.R, a, sz, 0); Logico(0, sz);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XNegNot(ref Pd p)
    {
        int sz = p.Sz;
        Ciclos += p.Cyc;
        uint d = LeerEa(ref p, sz, out uint a), r;
        if (p.X == 2) { r = ~d & Mask(sz); Logico(r, sz); }
        else r = Resta(0, d, sz, p.X == 0);
        EscribirEa(p.K, p.R, a, sz, r);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XTst(ref Pd p) { int sz = p.Sz; Ciclos += p.Cyc; Logico(LeerEa(ref p, sz, out _), sz); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XMul(ref Pd p)
    {
        int rx = p.R2;
        Ciclos += p.Cyc;
        uint r = p.X == 0 ? (D[rx] & 0xFFFF) * LeerEa(ref p, 2, out _) : (uint)((short)D[rx] * (short)LeerEa(ref p, 2, out _));
        D[rx] = r; Logico(r, 4); Ciclos += 66;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XExg(ref Pd p)
    {
        Ciclos += 4;
        int rx = p.R2, ry = p.R;
        if (p.X == 0) (D[rx], D[ry]) = (D[ry], D[rx]);
        else if (p.X == 1) (A[rx], A[ry]) = (A[ry], A[rx]);
        else (D[rx], A[ry]) = (A[ry], D[rx]);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XShiftReg(ref Pd p)
    {
        Ciclos += 4;
        int sz = p.Sz, reg = p.R, q = p.R2;
        int cuenta = (p.Y & 2) != 0 ? (int)(D[q] & 63) : (q == 0 ? 8 : q);
        uint res = Desplazar(p.X, (p.Y & 1) != 0, D[reg], cuenta, sz);
        D[reg] = (D[reg] & ~Mask(sz)) | res;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XShiftMem(ref Pd p)
    {
        Ciclos += p.Cyc;
        uint d = LeerEa(ref p, 2, out uint a);
        uint r = Desplazar(p.X, p.Y != 0, d, 1, 2);
        EscribirEa(p.K, p.R, a, 2, r);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    void XBits(ref Pd p)
    {
        Ciclos += p.Cyc;
        uint n = p.Y != 0 ? D[p.R2] : p.I;
        int tipo = p.X;
        if (p.K == EDn)
        {
            int r = p.R; uint m = 1u << (int)(n & 31);
            Z = (D[r] & m) == 0;
            if (tipo == 1) D[r] ^= m; else if (tipo == 2) D[r] &= ~m; else if (tipo == 3) D[r] |= m;
            Ciclos += 2;
            return;
        }
        uint bm = 1u << (int)(n & 7);
        uint v = LeerEa(ref p, 1, out uint a);
        Z = (v & bm) == 0;
        if (tipo == 0) return;
        v = tipo == 1 ? v ^ bm : tipo == 2 ? v & ~bm : v | bm;
        EscribirEa(p.K, p.R, a, 1, v);
    }

    // ---- manejadores especializados (MOVE / MOVEA / ALU a Dn / RMW) ----
    // Una instancia generica por combinacion de modo de origen / destino, tamano y operacion: los parametros de tipo (structs) son
    // constantes para el JIT, asi que los switch de modo / tamano / operacion desaparecen y queda un solo salto indirecto por
    // instruccion. Mismo codigo que XMove / XMovea / XAluDn / Rmw (orden de accesos, ciclos y banderas iguales). Sin codigo dinamico:
    // las instancias estan escritas abajo (Llenar*) y el JIT las compila como cualquier metodo.
    abstract class Hd { public abstract void Run(M68000 c, ref Pd p); }
    sealed class HdMove<S, Dd, T> : Hd where S : struct, IModo where Dd : struct, IModo where T : struct, ITam { public override void Run(M68000 c, ref Pd p) => GMove<S, Dd, T>(c, ref p); }
    sealed class HdMovea<S, T> : Hd where S : struct, IModo where T : struct, ITam { public override void Run(M68000 c, ref Pd p) => GMovea<S, T>(c, ref p); }
    sealed class HdAlu<S, T, O> : Hd where S : struct, IModo where T : struct, ITam where O : struct, IOper { public override void Run(M68000 c, ref Pd p) => GAlu<S, T, O>(c, ref p); }
    sealed class HdRmw<F, Dd, T, O> : Hd where F : struct, IFuente where Dd : struct, IModo where T : struct, ITam where O : struct, IOper { public override void Run(M68000 c, ref Pd p) => GRmw<F, Dd, T, O>(c, ref p); }
    interface IModo { static abstract byte M { get; } }
    interface ITam { static abstract int T { get; } }
    interface IOper { static abstract byte O { get; } }
    interface IFuente { static abstract bool Inm { get; } }
    struct MDn : IModo { public static byte M => EDn; }
    struct MAn : IModo { public static byte M => EAn; }
    struct MInd : IModo { public static byte M => EInd; }
    struct MPost : IModo { public static byte M => EPost; }
    struct MPre : IModo { public static byte M => EPre; }
    struct MD16 : IModo { public static byte M => ED16; }
    struct MIdx : IModo { public static byte M => EIdx; }
    struct MAbs : IModo { public static byte M => EAbs; }
    struct MImm : IModo { public static byte M => EImm; }
    struct T1 : ITam { public static int T => 1; }
    struct T2 : ITam { public static int T => 2; }
    struct T4 : ITam { public static int T => 4; }
    struct OpOr : IOper { public static byte O => OOr; }
    struct OpAnd : IOper { public static byte O => OAnd; }
    struct OpSub : IOper { public static byte O => OSub; }
    struct OpAdd : IOper { public static byte O => OAdd; }
    struct OpEor : IOper { public static byte O => OEor; }
    struct OpCmp : IOper { public static byte O => OCmp; }
    struct FDn : IFuente { public static bool Inm => false; }
    struct FImm : IFuente { public static bool Inm => true; }

    static Hd[]? _hs;
    static readonly List<Hd> _lista = new();
    static readonly ushort[] _iMove = new ushort[9 * 9 * 3], _iMovea = new ushort[9 * 2], _iAlu = new ushort[9 * 3 * 7], _iRmw = new ushort[2 * 9 * 3 * 7];
    static int Zi(int sz) => sz == 1 ? 0 : sz == 2 ? 1 : 2;
    static ushort Anotar(Hd h) { _lista.Add(h); return (ushort)(_lista.Count - 1); }

    static ushort Especializado(ref Pd p)
    {
        switch (p.H)
        {
            case HMove: return _iMove[(p.K * 9 + p.K2) * 3 + Zi(p.Sz)];
            case HMovea: return _iMovea[p.K * 2 + (p.Sz == 4 ? 1 : 0)];
            case HAluDn: return _iAlu[(p.K * 3 + Zi(p.Sz)) * 7 + p.X];
            case HRmwDn: return _iRmw[((0 * 9 + p.K) * 3 + Zi(p.Sz)) * 7 + p.X];
            case HRmwImm: return _iRmw[((1 * 9 + p.K) * 3 + Zi(p.Sz)) * 7 + p.X];
        }
        return 0;
    }

    static void LlenarEspecializados()
    {
        _lista.Add(null!);                         // 0 = sin especializar
        LlFuente<MDn>(); LlFuente<MAn>(); LlFuente<MInd>(); LlFuente<MPost>(); LlFuente<MPre>();
        LlFuente<MD16>(); LlFuente<MIdx>(); LlFuente<MAbs>(); LlFuente<MImm>();
        LlRmw<MDn>(); LlRmw<MAn>(); LlRmw<MInd>(); LlRmw<MPost>(); LlRmw<MPre>(); LlRmw<MD16>(); LlRmw<MIdx>(); LlRmw<MAbs>();
        _hs = _lista.ToArray();
    }
    static void LlFuente<S>() where S : struct, IModo
    {
        LlMove<S, MDn>(); LlMove<S, MInd>(); LlMove<S, MPost>(); LlMove<S, MPre>(); LlMove<S, MD16>(); LlMove<S, MIdx>(); LlMove<S, MAbs>();
        _iMovea[S.M * 2] = Anotar(new HdMovea<S, T2>()); _iMovea[S.M * 2 + 1] = Anotar(new HdMovea<S, T4>());
        LlAlu<S, T1>(); LlAlu<S, T2>(); LlAlu<S, T4>();
    }
    static void LlMove<S, Dd>() where S : struct, IModo where Dd : struct, IModo
    {
        int b = (S.M * 9 + Dd.M) * 3;
        _iMove[b] = Anotar(new HdMove<S, Dd, T1>()); _iMove[b + 1] = Anotar(new HdMove<S, Dd, T2>()); _iMove[b + 2] = Anotar(new HdMove<S, Dd, T4>());
    }
    static void LlAlu<S, T>() where S : struct, IModo where T : struct, ITam
    {
        int b = (S.M * 3 + Zi(T.T)) * 7;
        _iAlu[b + OOr] = Anotar(new HdAlu<S, T, OpOr>()); _iAlu[b + OAnd] = Anotar(new HdAlu<S, T, OpAnd>()); _iAlu[b + OSub] = Anotar(new HdAlu<S, T, OpSub>());
        _iAlu[b + OAdd] = Anotar(new HdAlu<S, T, OpAdd>()); _iAlu[b + OCmp] = Anotar(new HdAlu<S, T, OpCmp>());
    }
    static void LlRmw<Dd>() where Dd : struct, IModo
    {
        LlRmw2<FDn, Dd, T1>(); LlRmw2<FDn, Dd, T2>(); LlRmw2<FDn, Dd, T4>();
        LlRmw2<FImm, Dd, T1>(); LlRmw2<FImm, Dd, T2>(); LlRmw2<FImm, Dd, T4>();
    }
    static void LlRmw2<F, Dd, T>() where F : struct, IFuente where Dd : struct, IModo where T : struct, ITam
    {
        int b = (((F.Inm ? 1 : 0) * 9 + Dd.M) * 3 + Zi(T.T)) * 7;
        _iRmw[b + OOr] = Anotar(new HdRmw<F, Dd, T, OpOr>()); _iRmw[b + OAnd] = Anotar(new HdRmw<F, Dd, T, OpAnd>()); _iRmw[b + OEor] = Anotar(new HdRmw<F, Dd, T, OpEor>());
        _iRmw[b + OSub] = Anotar(new HdRmw<F, Dd, T, OpSub>()); _iRmw[b + OAdd] = Anotar(new HdRmw<F, Dd, T, OpAdd>()); _iRmw[b + OCmp] = Anotar(new HdRmw<F, Dd, T, OpCmp>());
    }

    /// <summary>LeerEa con el modo constante (para los genericos).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    uint LeerK(byte k, ref Pd p, int sz, out uint a)
    {
        a = 0;
        if (k == EDn) return D[p.R] & Mask(sz);
        if (k == EAn) return A[p.R] & Mask(sz);
        if (k == EImm) return p.V;
        a = DirEa(k, p.R, p.V, p.St);
        return RMem(a, sz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void GMove<S, Dd, T>(M68000 c, ref Pd p) where S : struct, IModo where Dd : struct, IModo where T : struct, ITam
    {
        int sz = T.T;
        c.Ciclos += p.Cyc;
        uint v = c.LeerK(S.M, ref p, sz, out _);
        c.Ciclos += p.Cyc2;
        if (Dd.M == EDn) { c.Logico(v, sz); uint m = Mask(sz); c.D[p.R2] = (c.D[p.R2] & ~m) | (v & m); return; }
        uint a = c.DirEa(Dd.M, p.R2, p.V2, p.St2);
        c.Logico(v, sz);
        c.WMem(a, sz, v);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void GMovea<S, T>(M68000 c, ref Pd p) where S : struct, IModo where T : struct, ITam
    {
        int sz = T.T;
        c.Ciclos += p.Cyc;
        uint v = c.LeerK(S.M, ref p, sz, out _);
        c.A[p.R2] = Sext(v, sz);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void GAlu<S, T, O>(M68000 c, ref Pd p) where S : struct, IModo where T : struct, ITam where O : struct, IOper
    {
        int sz = T.T, rx = p.R2;
        c.Ciclos += p.Cyc;
        uint s = c.LeerK(S.M, ref p, sz, out _), r;
        uint m = Mask(sz);
        var d = c.D;
        if (O.O == OOr) { r = (d[rx] | s) & m; c.Logico(r, sz); }
        else if (O.O == OAnd) { r = (d[rx] & s) & m; c.Logico(r, sz); }
        else if (O.O == OSub) r = c.RestaI(d[rx], s, sz, false, true);
        else if (O.O == OAdd) r = c.SumaI(d[rx], s, sz, false, true, true);
        else { c.RestaI(d[rx], s, sz, false, false); return; }   // CMP
        d[rx] = (d[rx] & ~m) | r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static void GRmw<F, Dd, T, O>(M68000 c, ref Pd p) where F : struct, IFuente where Dd : struct, IModo where T : struct, ITam where O : struct, IOper
    {
        int sz = T.T;
        uint s = F.Inm ? p.I : c.D[p.R2];
        c.Ciclos += p.Cyc;
        uint d = c.LeerK(Dd.M, ref p, sz, out uint a), r;
        if (O.O == OOr) { r = (d | s) & Mask(sz); c.Logico(r, sz); }
        else if (O.O == OAnd) { r = (d & s) & Mask(sz); c.Logico(r, sz); }
        else if (O.O == OEor) { r = (d ^ s) & Mask(sz); c.Logico(r, sz); }
        else if (O.O == OSub) r = c.RestaI(d, s, sz, false, true);
        else if (O.O == OAdd) r = c.SumaI(d, s, sz, false, true, true);
        else { c.RestaI(d, s, sz, false, false); return; }        // CMP
        c.EscribirEa(Dd.M, p.R, a, sz, r);
    }
}

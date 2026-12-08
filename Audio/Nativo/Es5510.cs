namespace SoundNative;

/// <summary>ES5510 (ESP) de taito_en, checkpoint 00025. Modelo determinista del DSP corriendo el microcodigo que el 68000
/// carga en el arranque (decision U2). Semantica tomada de MAME 0.289 es5510.cpp (host_w, execute_run, read_reg, write_reg,
/// alu_operation, run_once) y esqpump.cpp (una pasada completa del programa por muestra de salida del ES5505).
/// Tipos replicados de es5510.h (ccr/cmr int8, ser/dil/dol int16, machl int64 48 bits) para igualar el redondeo.</summary>
public sealed class Es5510
{
    const int DramSize = 1 << 20, DramMask = DramSize - 1;
    const byte FN = 0x80, FC = 0x40, FV = 0x20, FLT = 0x10, FZ = 0x08, FNOT = 0x04, FMASK = FN | FC | FV | FLT | FZ;
    const int SrcReg = 1, SrcDelay = 2;   // SRC_DST_BOTH = 3
    const int OpCmp = 4;

    static readonly int[,] OperandSelect = {          // {alu_src, alu_dst, mac_src, mac_dst}
        {1,1,1,1},{1,1,1,2},{1,1,1,3},{1,1,2,1},{1,1,2,3},{1,2,1,1},{1,2,2,1},{1,3,1,1},
        {1,3,2,1},{2,1,1,1},{2,1,1,2},{2,1,1,3},{2,1,2,1},{2,1,2,3},{2,3,1,1},{2,3,2,1} };
    static readonly int[] AluOperands = { 2, 2, 2, 2, 2, 2, 2, 2, 1, 1, 1, 1, 1, 1, 1, 0 };
    // RAM_CONTROL: ciclo (0 read, 1 write, 2 dump fifo) y acceso (0 delay, 1 tabla A, 2 tabla B, 3 I/O)
    static readonly int[] RamCycle = { 0, 1, 0, 1, 0, 2, 0, 1 };
    static readonly int[] RamAccess = { 0, 0, 1, 1, 2, 0, 3, 3 };

    struct RamOp { public int Cycle, Address; public bool Io; }

    bool haltAsserted, halted;          // estado inicial tras device_reset: RUNNING
    byte pc;
    readonly int[] gpr = new int[0xC0];
    readonly ulong[] instr = new ulong[160];
    readonly short[] dram = new short[DramSize];
    short ser0r, ser0l, ser1r, ser1l, ser2r, ser2l, ser3r, ser3l, dil;
    long machl; bool macOverflow;
    int memsiz = 0x00FFFFFF, memmask = 0, memincrement = 0x01000000, dlength, abase, bbase, dbase, sigreg;
    sbyte memshift = 24; int mulshift = 2;
    sbyte ccr, cmr;
    readonly short[] dol = new short[2]; int dolCount;
    int dolLatch, dilLatch, gprLatch; uint dadrLatch; ulong instrLatch; byte ramSel, hostControl = 0x04;

    // pipeline
    byte aluAReg, aluBReg, aluOp; int aluSrc, aluDst, aluA, aluB; bool aluUpdateCcr, aluWrite;
    byte macCReg, macDReg; int macSrc, macDst, macC, macD; bool macAcc, macWrite;
    RamOp ram, ramP, ramPP;

    /// <summary>Salida del programa (ser3l/ser3r), int16 como en esqpump (ser_r(6)/ser_r(7)).</summary>
    public short SalidaL => ser3l;
    public short SalidaR => ser3r;
    /// <summary>esp_halted de la bomba (DUART OP6); tras el arranque del juego el ESP corre (frame 221, 00025 paso 2).</summary>
    public bool BombaDetenida;

    static int Sext24(int v) => (v << 8) >> 8;
    static byte SetF(byte f, byte flag, bool on) => on ? (byte)(f | flag) : (byte)(f & ~flag);

    // ---- interfaz host (host_w) ----
    public void HostW(int offset, byte data)
    {
        switch (offset)
        {
            case 0x00: gprLatch = (gprLatch & 0x00FFFF) | data << 16; break;
            case 0x01: gprLatch = (gprLatch & 0xFF00FF) | data << 8; break;
            case 0x02: gprLatch = (gprLatch & 0xFFFF00) | data; break;
            case >= 0x03 and <= 0x08:
                { int sh = 8 * (8 - offset); instrLatch = (instrLatch & ~(0xFFUL << sh)) | (ulong)data << sh; break; }
            case 0x0C: dolLatch = (dolLatch & 0x00FFFF) | data << 16; break;
            case 0x0D: dolLatch = (dolLatch & 0xFF00FF) | data << 8; break;
            case 0x0E: dolLatch = (dolLatch & 0xFFFF00) | data; break;
            case 0x0F:
                {
                    dadrLatch = (dadrLatch & 0x00FFFF) | (uint)data << 16;
                    int address = ((int)dadrLatch & memmask) >> memshift;
                    if (ramSel != 0) dilLatch = dram[address & DramMask] << 8; else dram[address & DramMask] = (short)(dolLatch >> 8);
                    break;
                }
            case 0x10: dadrLatch = (dadrLatch & 0xFF00FF) | (uint)data << 8; break;
            case 0x11: dadrLatch = (dadrLatch & 0xFFFF00) | data; break;
            case 0x12:
                hostControl = (byte)((hostControl & 0x4) | (data & 0x3));
                if ((hostControl & 2) != 0) { if (halted) Array.Clear(dram); hostControl &= unchecked((byte)~0x2); }
                break;
            case 0x14: ramSel = (byte)(data & 0x80); break;
            case 0x1F: if (haltAsserted) halted = true; break;
            case 0x80:
                if (data < 0xA0) instrLatch = instr[data];
                if (data < 0xC0) gprLatch = gpr[data] & 0xFFFFFF; else if (data >= 0xEA) gprLatch = ReadReg(data);
                break;
            case 0xA0: WriteReg(data, gprLatch); break;
            case 0xC0: if (data < 0xA0) instr[data] = instrLatch & 0xFFFFFFFFFFFFUL; break;
            case 0xE0: if (data < 0xA0) instr[data] = instrLatch; WriteReg(data, gprLatch); break;
        }
    }

    /// <summary>00028: host_r (lectura del 68000): latches GPR/INSTR/DIL/DOL/DADR, control y PC. El PC (0x16) se lee como
    /// 0x27 (lo que espera C19DAA: pc &lt; 0x28); toque R: sin ejecucion concurrente del ESP en el nativo.</summary>
    public byte HostR(int offset) => offset switch
    {
        0x00 => (byte)(gprLatch >> 16), 0x01 => (byte)(gprLatch >> 8), 0x02 => (byte)gprLatch,
        >= 0x03 and <= 0x08 => (byte)(instrLatch >> (8 * (8 - offset))),
        0x09 => (byte)(dilLatch >> 16), 0x0A => (byte)(dilLatch >> 8), 0x0B => (byte)dilLatch,
        0x0C => (byte)(dolLatch >> 16), 0x0D => (byte)(dolLatch >> 8), 0x0E => (byte)dolLatch,
        0x0F => (byte)(dadrLatch >> 16), 0x10 => (byte)(dadrLatch >> 8), 0x11 => (byte)dadrLatch,
        0x12 => hostControl,
        0x16 => 0x27,
        _ => 0
    };

    /// <summary>00044: diferencias de estado programable (INSTR, GPR, registros especiales, DRAM, halt/control) contra otro chip.</summary>
    public List<string> Diferencias(Es5510 o)
    {
        var r = new List<string>();
        for (int i = 0; i < instr.Length; i++) if (instr[i] != o.instr[i]) r.Add($"instr[{i:X2}] {instr[i]:X12}/{o.instr[i]:X12}");
        for (int i = 0; i < gpr.Length; i++) if (gpr[i] != o.gpr[i]) r.Add($"gpr[{i:X2}] {gpr[i] & 0xFFFFFF:X6}/{o.gpr[i] & 0xFFFFFF:X6}");
        void C(string n, long a, long b) { if (a != b) r.Add($"{n} {a:X}/{b:X}"); }
        C("memsiz", memsiz, o.memsiz); C("memmask", memmask, o.memmask); C("memshift", memshift, o.memshift);
        C("dlength", dlength, o.dlength); C("abase", abase, o.abase); C("bbase", bbase, o.bbase); C("dbase", dbase, o.dbase);
        C("sigreg", sigreg, o.sigreg); C("ccr", ccr, o.ccr); C("cmr", cmr, o.cmr); C("mulshift", mulshift, o.mulshift);
        C("halted", halted ? 1 : 0, o.halted ? 1 : 0); C("haltAsserted", haltAsserted ? 1 : 0, o.haltAsserted ? 1 : 0);
        C("hostControl", hostControl, o.hostControl); C("ramSel", ramSel, o.ramSel);
        int nd = 0; for (int i = 0; i < dram.Length; i++) if (dram[i] != o.dram[i]) nd++;
        if (nd > 0) r.Add($"dram {nd} palabras");
        return r;
    }

    /// <summary>Reproduce una captura de escrituras host (lineas "X frame us off val" de tools/es5510/sonda_esp.lua): el
    /// arranque del 68000 de sonido (C1089E y siguientes, no traducido) se toma como dato, igual que la RAM semilla.</summary>
    public static Es5510 DesdeCaptura(string ruta)
    {
        var e = new Es5510();
        foreach (var l in File.ReadLines(ruta))
        {
            if (!l.StartsWith("X ")) continue;
            var p = l.Split(' ');
            e.HostW(Convert.ToInt32(p[3], 16) >> 1, (byte)Convert.ToInt32(p[4], 16));
        }
        return e;
    }

    // ---- bomba: una muestra (esqpump sound_stream_update) ----
    /// <summary>Entradas int16 ya truncadas (s32(x*32768) -> int16): canal 1 (ser0), 2 (ser1), 3 (ser2), L/R.</summary>
    public void Muestra(short c1l, short c1r, short c2l, short c2r, short c3l, short c3r)
    {
        ser0l = c1l; ser0r = c1r; ser1l = c2l; ser1r = c2r; ser2l = c3l; ser2r = c3r;
        if (BombaDetenida) return;
        // run_once: HALT off, una instruccion, HALT on, correr hasta END
        haltAsserted = false; Paso();
        haltAsserted = true;
        int guard = 0;
        while (!halted && guard++ < 4096) Paso();
    }

    void Paso()
    {
        if (halted)
        {
            if (!haltAsserted) { halted = false; hostControl |= 0x04; pc = 0; }
            else hostControl &= unchecked((byte)~0x04);
            return;
        }
        ramPP = ramP; ramP = ram;
        ulong ins = instr[pc];
        if (ramPP.Cycle != 1) dil = ramPP.Io ? (short)0 : dram[ramPP.Address & DramMask];

        int rc = (int)((ins >> 3) & 7);
        ram.Cycle = RamCycle[rc]; ram.Io = RamAccess[rc] == 3;
        int offset = gpr[pc];
        switch (RamAccess[rc])
        {
            case 0: ram.Address = (((dbase + offset) % (dlength + memincrement)) & memmask) >> memshift; break;
            case 1: ram.Address = ((abase + offset) & memmask) >> memshift; break;
            case 2: ram.Address = ((bbase + offset) & memmask) >> memshift; break;
            case 3: ram.Address = offset & 0x00FFFFF0; break;
        }

        int sel = (int)((ins >> 8) & 0xF);
        bool skippable = (ins & 0x80) != 0, skip = false;
        if (skippable)
        {
            bool sat = (ccr & cmr & FMASK) != 0;
            if ((cmr & FNOT) != 0) sat = !sat;
            skip = sat;
        }

        // MAC N-1
        if (macWrite)
        {
            long product = ((long)Sext24(macC) * Sext24(macD)) << mulshift;
            long result = macAcc ? product + machl : product;
            macOverflow = result < -(1L << 47) || result >= (1L << 47);
            machl = result;
            int tmp = macOverflow ? (machl < 0 ? 0x00800000 : 0x007FFFFF) : (int)((result & 0x0000FFFFFF000000L) >> 24);
            if ((macDst & SrcReg) != 0) WriteReg(macCReg, tmp);
            if ((macDst & SrcDelay) != 0) WriteDol(tmp);
        }

        // arranque MAC N
        macCReg = (byte)(ins >> 32); macDReg = (byte)(ins >> 40);
        macSrc = OperandSelect[sel, 2]; macDst = OperandSelect[sel, 3];
        macAcc = ((ins >> 6) & 1) != 0; macWrite = !skip;
        macC = macSrc == SrcReg ? ReadReg(macCReg) : dil << 8;
        macD = ReadReg(macDReg);

        // ALU N-1
        if (aluWrite)
        {
            byte flags = (byte)ccr;
            int res = AluOperation(aluOp, aluA, aluB, ref flags);
            if (aluOp != OpCmp)
            {
                if ((aluDst & SrcReg) != 0) WriteReg(aluAReg, res);
                if ((aluDst & SrcDelay) != 0) WriteDol(res);
            }
            if (aluUpdateCcr) ccr = (sbyte)flags;
        }

        // arranque ALU N
        aluAReg = (byte)(ins >> 16); aluBReg = (byte)(ins >> 24); aluOp = (byte)((ins >> 12) & 0xF);
        aluSrc = OperandSelect[sel, 0]; aluDst = OperandSelect[sel, 1];
        aluWrite = !skip || aluOp == OpCmp; aluUpdateCcr = !skippable || aluOp == OpCmp;
        if (aluOp == 0xF) End();
        else if (AluOperands[aluOp] == 1) aluB = aluSrc == SrcReg ? ReadReg(aluBReg) : dil << 8;
        else { aluA = aluSrc == SrcReg ? ReadReg(aluAReg) : dil << 8; aluB = ReadReg(aluBReg); }

        // RAM N-1
        if (ramP.Cycle != 0)
        {
            if (ramP.Cycle == 1 && !ramP.Io) dram[ramP.Address & DramMask] = dol[0];
            dol[0] = dol[1];
            if (dolCount > 0) dolCount--;
        }
        pc++;
    }

    void End()
    {
        if (haltAsserted) { halted = true; hostControl &= unchecked((byte)~0x04); }
        dbase -= memincrement;
        if (dbase < 0) dbase = dlength;
        if (!halted) pc = 0;
    }

    void WriteDol(int v)
    {
        short d16 = (short)(v >> 8);
        if (dolCount >= 2) { dol[0] = dol[1]; dol[1] = d16; } else dol[dolCount++] = d16;
    }

    int ReadReg(byte r)
    {
        if (r < 0xC0) return gpr[r];
        return r switch
        {
            234 => ser0r << 8, 235 => ser0l << 8, 236 => ser1r << 8, 237 => ser1l << 8,
            238 => ser2r << 8, 239 => ser2l << 8, 240 => ser3r << 8, 241 => ser3l << 8,
            242 => macOverflow ? (machl < 0 ? 0 : 0x00FFFFFF) : (int)(machl & 0x00FFFFFF),
            243 => macOverflow ? (machl < 0 ? 0x00800000 : 0x007FFFFF) : (int)((machl >> 24) & 0x00FFFFFF),
            244 => dil << 8, 245 => dlength, 246 => abase, 247 => bbase, 248 => dbase, 249 => sigreg,
            250 => ccr << 16, 251 => cmr << 16, 252 => 0x00FFFFFF, 253 => 0x00800000, 254 => 0x007FFFFF,
            _ => 0,
        };
    }

    void WriteReg(byte r, int v)
    {
        v &= 0x00FFFFFF;
        if (r < 0xC0) { gpr[r] = v; return; }
        short s16 = (short)((v >> 8) & 0xFFFF);
        switch (r)
        {
            case 234: ser0r = s16; break; case 235: ser0l = s16; break;
            case 236: ser1r = s16; break; case 237: ser1l = s16; break;
            case 238: ser2r = s16; break; case 239: ser2l = s16; break;
            case 240: ser3r = s16; break; case 241: ser3l = s16; break;
            case 242: { long m = machl & (0xFFFFFFL << 24); machl = ((m | (long)v) << 16) >> 16; break; }
            case 243: { long m = machl & 0xFFFFFFL; machl = ((m | (long)v << 24) << 16) >> 16; macOverflow = false; break; }
            case 244:
                {
                    int n = 0, x = v; while ((x & 1) == 1) { n++; x >>= 1; }
                    memshift = (sbyte)n; memsiz = 0x00FFFFFF >> (24 - n); memmask = 0x00FFFFFF & ~memsiz;
                    memincrement = 1 << n; dbase &= memmask; break;
                }
            case 245: dlength = v; break; case 246: abase = v; break; case 247: bbase = v; break; case 248: dbase = v; break;
            case 249: sigreg = v; mulshift = (sigreg & (1 << 22)) != 0 ? 1 : 2; break;
            case 250: ccr = (sbyte)((v >> 16) & FMASK); break;
            case 251: cmr = (sbyte)((v >> 16) & (FMASK | FNOT)); break;
        }
    }

    static int Add(int a, int b, ref byte f)
    {
        int aS = a & 0x800000, bS = b & 0x800000, r = a + b, rS = r & 0x800000;
        bool ov = aS == bS && aS != rS, neg = rS != 0;
        f = SetF(f, FC, (r & 0x01000000) != 0); f = SetF(f, FN, neg); f = SetF(f, FZ, (r & 0xFFFFFF) == 0);
        f = SetF(f, FV, ov); f = SetF(f, FLT, (ov && !neg) || (!ov && neg));
        return r & 0xFFFFFF;
    }
    static int Saturate(int v, ref byte f, bool neg)
    {
        if ((f & FV) == 0) return v;
        f = SetF(f, FN, neg); f = (byte)(f & ~FZ);
        return neg ? 0x00800000 : 0x007FFFFF;
    }
    static int Negate(int v) => ((v ^ 0xFFFFFF) + 1) & 0xFFFFFF;
    static int Asl(int value, int shift, ref byte f)
    {
        int s24 = value & 0xFFFFFF;
        bool carry = ((s24 >> (24 - shift)) & 1) != 0;
        long sh = (long)Sext24(s24) << shift;
        bool ov = sh > 0x7FFFFF || sh < -0x800000;
        int r = ov ? (sh < 0 ? 0x800000 : 0x7FFFFF) : (int)sh & 0xFFFFFF;
        f = SetF(f, FC, carry); f = SetF(f, FV, ov); f = SetF(f, FN, (r & 0x800000) != 0); f = SetF(f, FZ, (r & 0xFFFFFF) == 0);
        return r;
    }

    static int AluOperation(byte op, int a, int b, ref byte f)
    {
        switch (op)
        {
            case 0x0: { int t = Add(a, b, ref f); return Saturate(t, ref f, (a & 0x800000) != 0); }
            case 0x1: { int t = Add(a, Negate(b), ref f); return Saturate(t, ref f, (a & 0x800000) != 0); }
            case 0x2: return Add(a, b, ref f);
            case 0x3: return Add(a, Negate(b), ref f);
            case 0x4: Add(a, Negate(b), ref f); return a;
            case 0x5: a &= b; f = SetF(f, FN, (a & 0x800000) != 0); f = SetF(f, FZ, a == 0); return a;
            case 0x6: a |= b; f = SetF(f, FN, (a & 0x800000) != 0); f = SetF(f, FZ, a == 0); return a;
            case 0x7: a ^= b; f = SetF(f, FN, (a & 0x800000) != 0); f = SetF(f, FZ, a == 0); return a;
            case 0x8:
                {
                    f = (byte)(f & ~FN); bool n = (b & 0x800000) != 0; f = SetF(f, FC, n);
                    int r = n ? (0xFFFFFF ^ b) : b; f = SetF(f, FZ, (r & 0xFFFFFF) == 0); return r;
                }
            case 0x9: return b;
            case 0xA: return Asl(b, 2, ref f);
            case 0xB: return Asl(b, 8, ref f);
            case 0xC: f = (byte)(f & ~FN); f = SetF(f, FC, (b & 0x800000) != 0); return (b << 15) & 0x7FFFFF;
            case 0xD: return Add(0x7FFFFF, Negate(b), ref f);
            case 0xE: f = SetF(f, FN, (b & 0x800000) != 0); f = SetF(f, FC, (b & 1) != 0); return (b >> 1) | (b & 0x800000);
            default: return 0;
        }
    }
}

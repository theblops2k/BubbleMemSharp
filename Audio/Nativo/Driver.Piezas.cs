namespace SoundNative;

// Piezas (0x5E5C + b*0x28), validacion/encadenado y handlers de campos 83/84/86/87/88/89/8A/8B.
// Fuente: data/decompilacion/snd_flujo.asm (C12A46..C13146, C131F8, C1395E, C158AE..C15A18, C14094, C11C1A);
// analisis en Checkpoints/evidencia/00005-paso-04-pieza-play-stop.txt.
public sealed partial class Driver
{
    // ---------------- estructura de pieza ----------------

    /// <summary>C12A46: A0 = 0x5E5C + b*0x28 (mulu.w + lea con D0.w); D0 = 0.</summary>
    void Sub_C12A46()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12A46); /* CIC00092 */
        A0 = 0x5E5C;
        D0 = Wd(D0) * 0x28;
        A0 += Sx16(D0);
        D0 = 0;
    }

    /// <summary>C12AB8: restaura el contexto de la pieza D0 en las globales del secuenciador y recalcula derivadas.</summary>
    void Sub_C12AB8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12AB8); /* CIC00092 */
        dCtx++;                                                     // 00065 diag FB3E
        D1 = SetW(D1, D0);
        Sub_C12A46();
        uint a0 = A0;                                   // move.w A0,-(A7)
        A0 += 8;
        WW(0xD09A, M.R16(A0)); A0 += 2;
        WW(0xD09E, M.R16(A0)); A0 += 2;
        WW(0xD0A4, M.R16(A0)); A0 += 2;
        WL(0xD0D0, M.R32(A0)); A0 += 4;
        WW(0xD0F4, M.R16(A0)); A0 += 2;
        WB(0xD463, M.R8(A0)); A0 += 1;
        WB(0xCFE3, 0);
        D0 = SetB(D0, M.R8(A0)); A0 += 1;
        bool bit7 = (D0 & 0x80) != 0;
        D0 &= ~0x80u;
        if (bit7) WB(0xCFE3, RB(0xCFE3) + 1);
        WB(0xD40F, D0);
        WW(0xD48E, M.R16(A0)); A0 += 2;
        WW(0xD490, M.R16(A0)); A0 += 2;
        WW(0xD4A8, M.R16(A0)); A0 += 2;
        WW(0xD0E6, M.R16(A0)); A0 += 2;
        Sub_C158CC();
        A3 = A0 + Sx16(D1);                             // lea (A0,D1.w),A3
        Sub_C15A18();
        WW(0xD0BA, D0);
        Sub_C159F0();
        WB(0xD0DC, D0);
        WB(0xD0DD, D1);
        D2 = RL(0xD0D0);
        Sub_C1395E();
        A0 = Sx16(a0);                                  // movea.w (A7)+,A0
    }

    /// <summary>C158AE: D1 = long en ($D404)+8+4*b (0 = pieza inexistente; devuelve Z).</summary>
    bool Sub_C158AE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC158AE); /* CIC00092 */
        D1 = SetW(D1, D1 << 2);
        A0 = RL(0xD404);
        D1 = M.R32(A0 + 8 + Sx16(D1));
        return D1 == 0;
    }

    /// <summary>C158CC: D1.w = word en ($D408)+8+2*b (offset de la cabecera de la pieza).</summary>
    void Sub_C158CC()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC158CC); /* CIC00092 */
        D1 = SetW(D1, D1 << 1);
        A0 = RL(0xD408);
        D1 = SetW(D1, M.R16(A0 + 8 + Sx16(D1)));
    }

    /// <summary>C1590C: D0 = long(A0+0x2C+D1)+4 ; D1 += D0.</summary>
    void Sub_C1590C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1590C); /* CIC00092 */
        D0 = M.R32(A0 + 0x2C + D1) + 4;
        D1 += D0;
    }

    void Sub_C15A18() => D0 = SetW(D0, M.R16(A3 + 0x12));

    /// <summary>C159F0/C159F8: D0 = byte bajo y D1 = byte alto de (A3+0x14).w ; $D0BC = D1.w.</summary>
    void Sub_C159F0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC159F0); /* CIC00092 */
        D0 = SetW(D0, M.R16(A3 + 0x14));
        D1 = SetW(D1, D0);
        D0 = SetW(D0, D0 & 0xFF);
        D1 = SetW(D1, Wd(D1) >> 8);
        WW(0xD0BC, D1);
    }

    /// <summary>C13936: D1.w = 0x180 >> D0 (cuenta de registro mod 64); D0.b = $D0DD.</summary>
    void Sub_C13936()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13936); /* CIC00092 */
        int n = (int)(D0 & 63);
        D1 = SetW(D1, n >= 16 ? 0 : 0x180u >> n);
        D0 = SetB(D0, RB(0xD0DD));
    }

    /// <summary>C13942: D0 = $D0DD * (0x180 >> $D0DC) (mulu.w).</summary>
    void Sub_C13942()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13942); /* CIC00092 */
        D0 = 0;
        D0 = SetB(D0, RB(0xD0DC));
        Sub_C13936();
        D0 = Wd(D0) * Wd(D1);
    }

    /// <summary>divu.w del 68000: D = resto:cociente; division por cero o desborde se informan (desborde deja D intacto).</summary>
    static bool Divu(ref uint d, uint divisor, uint addr)
    {
        divisor &= 0xFFFF;
        if (divisor == 0) throw new NoTraducido(addr, "divu.w por cero (excepcion 68000 vector 5)");
        uint q = d / divisor;
        if (q > 0xFFFF) return false;
        d = (d % divisor) << 16 | q;
        return true;
    }

    /// <summary>C1395E: derivadas de $D0D0 (D2) -> $D0B0, $D0CA, $D0B2, $D0B4, $D0CC.</summary>
    void Sub_C1395E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1395E); /* CIC00092 */
        Sub_C13942();
        D1 = D0;
        Divu(ref D2, D0, 0xC13962);
        WW(0xD0B0, D2);
        D2 = SetW(D2, 0);
        D2 = D2 >> 16 | D2 << 16;                       // swap
        D1 = SetW(D1, D1 - D2);
        WW(0xD0CA, D1);
        Sub_C13942();
        D0 = D1;
        Divu(ref D2, D1, 0xC13976);
        WW(0xD0B2, D2);
        D2 = D2 >> 16 | D2 << 16;
        WW(0xD0B4, D2);
        D0 = SetW(D0, D0 - D2);
        WW(0xD0CC, D0);
    }

    // ---------------- validacion y encadenado ----------------

    /// <summary>C12CA2: D5 = D1 = b; si existe: A1 = tabla de secciones. Devuelve Z (true = no existe o b == 0).</summary>
    bool Sub_C12CA2()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12CA2); /* CIC00092 */
        D5 = SetW(D5, D0);
        D1 = SetW(D1, D0);
        if (Sub_C158AE()) return true;
        Sub_C1590C();
        A1 = A0 + D1;
        D0 = SetW(D0, D5);
        return Wd(D0) == 0;                             // RAREZA: Z del move.w D5,D0 (b = 0 se toma como inexistente)
    }

    /// <summary>C12BEA: cuenta secciones de la pieza (+26); D2 = (+8) de la ultima vista; devuelve Z.</summary>
    bool Sub_C12BEA()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12BEA); /* CIC00092 */
        Sub_C12A46();
        D3 = 0; D6 = 0; D7 = 1;
        D1 = SetB(D1, M.R8(A0 + 0x26));
        for (;;)
        {
            if ((byte)D1 == 0) return true;
            D4 = SetW(D4, M.R16(A1 + Sx16(D3)));
            D4 = SetW(D4, D4 & 0xFF);
            if (Wd(D4) == 0xE9)
            {
                M.W8(A0 + 0x26, (byte)D6);
                return Wd(D1) == 0;
            }
            D0 = SetW(D0, M.R16(A1 + 2 + Sx16(D3)));
            D2 = SetW(D2, M.R16(A1 + 8 + Sx16(D3)));
            if (Wd(D2) == 0x64) D6 = SetW(D6, D7);
            D3 = SetW(D3, D3 + 0xA);
            D7 = SetW(D7, D7 + 1);
            D1 = SetB(D1, D1 - 1);
        }
    }

    /// <summary>C12CB8: guardia de los cuerpos de corrutina. false = abortar el cuerpo (addq #4,A7 ; rts).</summary>
    bool Sub_C12CB8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12CB8); /* CIC00092 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC12CDE); /* CIC00101 */
        bool bit7 = (D0 & 0x80) != 0;
        D0 &= ~0x80u;
        if (!bit7) return true;
        uint s2 = D2, s3 = D3, s4 = D4;                 // movem.w D2-D4,-(A7)
        void Rest() { D2 = Sx16(s2); D3 = Sx16(s3); D4 = Sx16(s4); } // movem.w (A7)+ extiende signo
        bool ok;
        if (Sub_C12CA2()) ok = false;
        else if (!Sub_C12BEA()) ok = false;
        else ok = Wd(D2) != 0x64;
        Rest();
        return ok;
    }

    /// <summary>C12DFE: D0 = pieza encadenada (byte +0xA6 de la cabecera) o 0; devuelve D0 != 0.</summary>
    bool Sub_C12DFE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12DFE); /* CIC00092 */
        D0 &= ~0x80u;
        if (Wd(D0) >= 0x64) { D0 = 0; return false; }
        D1 = SetW(D1, D0);
        Sub_C158CC();
        A3 = A0 + Sx16(D1);
        D0 = M.R8(A3 + 0xA6);
        return D0 != 0;
    }

    /// <summary>C12DE6: corrutina. Ejecuta el cuerpo (codigo que sigue al bsr) con D0 = b y luego con cada pieza
    /// encadenada; D0-D4/A6 se preservan entre vueltas; al final D0.w = b original.</summary>
    void Sub_C12DE6(Action cuerpo, uint cuerpoPc = 0)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12DE6); /* CIC00092 */
        if (cuerpoPc != 0) A6 = cuerpoPc;               // movea.l (A7)+,A6: A6 = direccion del cuerpo (se restaura por vuelta)
        uint d0w = Wd(D0);
        do
        {
            uint s0 = D0, s1 = D1, s2 = D2, s3 = D3, s4 = D4, s6 = A6;
            cuerpo();
            D0 = s0; D1 = s1; D2 = s2; D3 = s3; D4 = s4; A6 = s6;
        } while (Sub_C12DFE());
        D0 = SetW(D0, d0w);
    }

    /// <summary>C12F58: lee dos bytes: D0 = primero (pieza), D2 = segundo (parametro).</summary>
    void Sub_C12F58()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC12F58); /* CIC00092 */
        Sub_C12F08();
        D2 = D0;
        Sub_C12F08();
        (D0, D2) = (D2, D0);
    }

    // ---------------- pistas y voces ----------------

    /// <summary>C11C1A: A1 = voz D1 (tabla de words en $5DAA).</summary>
    void Sub_C11C1A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC11C1A); /* CIC00092 */
        A1 = 0x5DAA;
        D1 = SetB(D1, D1 << 1);
        A1 = Sx16(M.R16(A1 + Sx16(D1)));
        D1 = SetB(D1, (D1 & 0xFF) >> 1);
    }

    /// <summary>C14094: A1 = voz de la pista A6 (canal (A,A6), +8 si $D4BD); D1 se preserva.</summary>
    void Sub_C14094()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC14094); /* CIC00092 */
        uint s1 = D1;
        D1 = 0;
        D1 = SetB(D1, M.R8(A6 + 0xA));
        if (RB(0xD4BD) != 0) D1 = SetW(D1, D1 + 8);
        Sub_C11C1A();
        D1 = s1;
    }

    /// <summary>C13072: lee c, s, D3, D4; recorre las pistas de la pieza c; true = pista con (3,A6) == s (A1 = su voz):
    /// el llamador ejecuta su continuacion (jmp (A2)); false = rts directo al parser.</summary>
    bool Sub_C13072()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC13072); /* CIC00092 */
        Sub_C12F08();
        uint c = D0;
        Sub_C12F08(); D2 = D0;
        Sub_C12F08(); D3 = D0;
        Sub_C12F08(); D4 = D0;
        D0 = c;
        Sub_C12A46();
        A6 = Sx16(M.R16(A0 + 0x12));
        while (A6 != 0)
        {
            if ((M.R8(A6 + 2) & 0x80) == 0)
            {
                D1 = 0;
                Sub_C14094();
                if ((byte)D2 == M.R8(A6 + 3)) return true;
            }
            A6 = Sx16(M.R16(A6));
        }
        return false;
    }

    /// <summary>C131F8: para canales 1..8 busca la pista con (3,A6) == canal en la lista $D0F4 y llama C13B1E; $D48E = -1.</summary>
    void Sub_C131F8()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC131F8); /* CIC00092 */
        D1 = 1;
        do
        {
            A6 = Sx16(RW(0xD0F4));
            for (;;)
            {
                bool z = (M.R8(A6 + 2) & 0x80) == 0 && (byte)D1 == M.R8(A6 + 3);
                if (z)
                {
                    Sub_C14094();
                    uint s1 = D1, sa1 = A1;                 // movem.l D1/A1
                    Sub_C13B1E();                           // checkpoint 00006: notas de la voz a OFF
                    D1 = s1; A1 = sa1;
                    break;
                }
                A6 = Sx16(M.R16(A6));
                if (A6 == 0) break;
            }
            D1 = SetW(D1, D1 + 1);
        } while (Wd(D1) <= 8);
        WL(0xD48E, 0xFFFFFFFF);
    }

    // ---------------- handlers ----------------

    /// <summary>83 b (C12F2C): pieza.+00 = 0 y C131F8 sobre las pistas del contexto ACTUAL ($D0F4).</summary>
    void Cmd83_C12F2C()
    {
        Sub_C12F08();
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12A46();
            M.W16(A0, 0);
            Sub_C131F8();
        });
    }

    /// <summary>84 b (C12F42): restaura el contexto de b en las globales (C12AB8) y pieza.+00 = pieza.+1C.</summary>
    void Cmd84_C12F42()
    {
        Sub_C12F08();
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12AB8();
            M.W16(A0, M.R16(A0 + 0x1C));
        });
    }

    /// <summary>86 b p (C12F62): pieza.+20 (byte alto del nivel) = p ; pieza.+22 = 0.</summary>
    void Cmd86_C12F62()
    {
        Sub_C12F58();
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12A46();
            M.W8(A0 + 0x20, (byte)D2);
            M.W16(A0 + 0x22, 0);
        });
    }

    /// <summary>88 b q (C12F7A): pieza.+00 = pieza.+1C = q (word) ; pieza.+25 = q.</summary>
    void Cmd88_C12F7A()
    {
        Sub_C12F58();
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12A46();
            M.W16(A0, D2);
            M.W16(A0 + 0x1C, D2);
            M.W8(A0 + 0x25, (byte)D2);
        });
    }

    /// <summary>87 b x (C12F96): para cada pista activa de b: voz.+26 = voz.+2D = x. (No usado por el juego.)</summary>
    void Cmd87_C12F96()
    {
        Sub_C12F58();
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12A46();
            A6 = Sx16(M.R16(A0 + 0x12));
            while (A6 != 0)
            {
                if ((M.R8(A6 + 2) & 0x80) == 0)
                {
                    D1 = 0;
                    Sub_C14094();
                    M.W8(A1 + 0x26, (byte)D2);
                    M.W8(A1 + 0x2D, (byte)D2);
                }
                A6 = Sx16(M.R16(A6));
            }
        });
    }

    /// <summary>89 b p q r (C12FCC): pieza.+1E = +20 = p ; +1F = q ; +22 = ((q-p)&lt;&lt;8 * word[C089DC+2r]) * 2 >> 16.</summary>
    void Cmd89_C12FCC()
    {
        Sub_C12F58();
        uint b = Wd(D0);
        Sub_C12F08(); D3 = D0;
        Sub_C12F08(); D4 = D0;
        D0 = SetW(D0, b);
        Sub_C12DE6(() =>
        {
            if (!Sub_C12CB8()) return;
            Sub_C12A46();
            A1 = Sx16(A0);
            A0 = 0x140000;
            M.W8(A1 + 0x1E, (byte)D2);
            M.W8(A1 + 0x20, (byte)D2);
            M.W8(A1 + 0x1F, (byte)D3);
            D3 = SetB(D3, D3 - D2);
            D3 = SetW(D3, D3 << 8);
            D2 = SetW(D2, D3);
            D4 = SetW(D4, D4 + D4);
            A2 = 0xC089DC;
            D2 = (uint)((short)Wd(D2) * (short)M.R16(A2 + Sx16(D4)));
            D2 += D2;
            D2 = D2 >> 16 | D2 << 16;
            M.W16(A1 + 0x22, D2);
        });
    }

    /// <summary>8A c s v x (C130C6): voz.+20 = voz.+2C = v. (No usado por el juego.)</summary>
    void Cmd8A_C130C6()
    {
        if (!Sub_C13072()) return;
        M.W8(A1 + 0x20, (byte)D3);
        M.W8(A1 + 0x2C, (byte)D3);
    }

    /// <summary>8B c s v x (C130BA): voz.+26 = voz.+2D = v. (No usado por el juego.)</summary>
    void Cmd8B_C130BA()
    {
        if (!Sub_C13072()) return;
        M.W8(A1 + 0x26, (byte)D3);
        M.W8(A1 + 0x2D, (byte)D3);
    }
}

namespace SoundNative;

// Motor de voz ES5505 (tarea 3, TCB $FB54, PC inicial C16EF0) y tarea de envolventes (TCB $FB80, C18B16). Checkpoint 00008.
// Fuente: snd_flujo.asm C16EF0..C1A040; arbol ejecutado y artefactos de prefetch en
// Checkpoints/evidencia/00008-paso-02-arbol-c16ef0.txt. Las ramas no ejecutadas en MAME lanzan NoTraducido.
// La inicializacion de la tarea (C179DA, C19154, C16EF8..C16F08) corre en el arranque del juego: su estado viene en la RAM
// semilla y no se traduce aqui.
public sealed partial class Driver
{
    // ---------------- tarea FB54: bucle C16F0E ----------------

    /// <summary>Toma el siguiente mensaje de la cola <paramref name="q"/> (misma HIPOTESIS de scheduler que FB3E: entrega
    /// directa en +A o cabeza +E, como TRAP #6 C10C1E). Sin mensaje: bset #7 en (2) y (3) (dormida, 80,80 medido en MAME,
    /// 00012 paso 1); con mensaje: el planificador C10AF4 hace clr.w (2) al reanudar.</summary>
    uint TomarMensaje(uint q)
    {
        uint a = M.R16(q + 0xA);
        if (a != 0) { M.W16(q + 0xA, 0); M.W16(q + 2, 0); return Sx16(a); }
        uint h = M.R16(q + 0xE);
        if (h == 0) { M.W8(q + 2, (byte)(M.R8(q + 2) | 0x80)); M.W8(q + 3, (byte)(M.R8(q + 3) | 0x80)); return 0; }
        M.W16(q + 0xE, M.R16(Sx16(h)));
        if (M.R16(q + 0xE) == 0) M.W16(q + 0x10, 0);
        M.W16(q + 2, 0);
        return Sx16(h);
    }

    /// <summary>Tarea FB54: consume los mensajes encolados. Cada mensaje: C16F46 (tipo, D2, trap #4, tabla C16F64), handler,
    /// y de vuelta en C16F0E: C177F6 (arranque de las voces programadas) antes de volver a esperar (trap #6).</summary>
    public void TareaMotor()
    {
        keyOnsCapaPasada = 0;                                       // pasada nueva de FB54 (toque R, 00013)
        if (!ReanudarEsperaFB54()) return;                         // trap #5 de C16F30 (capas con retardo, 00011)
        for (uint m; (!OcupNotas || (NotasSubTick ? FinNotaOn < M.TiempoUs + UsTickNotas : M.TiempoUs >= FinNotaOn)) && (m = TomarMensaje(0xFFFFFB54)) != 0;)   // 00087 p3
        {
            A5 = m;
            bool notaOn = OcupNotas && M.R16(m + 2) == 0; int e0 = M.Es5505.Count;
            try
            {
                Despachar_C16F46();
                if (notaOn) FinNotaOn = Math.Max(FinNotaOn, M.TiempoUs) + (UsNotaFija > 0 ? UsNotaFija : UsNotaBase + UsNotaPorE * (M.Es5505.Count - e0));
                if (!Bucle_C16F0E()) return;                        // C16F0E: dormida por temporizador (trap #5)
            }
            catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0xFB54, e.Message)); }
        }
    }

    /// <summary>C16F46: mensaje A5 de FB54: tipo (2,A5) por la tabla C16F64, D2 = (4,A5), trap #4 y handler.</summary>
    void Despachar_C16F46()
    {
        uint tipo = M.R16(A5 + 2);
        A4 = Sx16(tipo);                                            // C16F46 movea.w (2,A5),A4
        if (Wd(A4) > 0xC) throw new NoTraducido(0xC16F80, "tipo de mensaje > C: trap #0 error 10");
        uint dest = M.R32(0xC16F64 + 2 * Wd(A4));
        D2 = M.R32(A5 + 4);
        Trap4();
        switch (dest)
        {
            case 0xC16F86: Tipo0_C16F86(); break;
            case 0xC17028: Tipo2_C17028(); break;
            default: throw new NoTraducido(dest, $"mensaje FB54 tipo {tipo:X}");
        }
    }

    /// <summary>C16F86: mensaje tipo 0 = nota ON. D2 = (4,mensaje).l: word baja = nodo N (N+4 canal/tecla, N+7 = 0).</summary>
    void Tipo0_C16F86()
    {
        Gancho?.Invoke(0xC16F86);
        WL(0xD81A, D2);
        A0 = Sx16(D2) + 4;
        D0 = SetW(D0, M.R16(A0)); A0 += 2;
        WW(0xD824, A0);
        WW(0xD81E, D0);
        D5 = RB(0xD81E);
        Sub_C177E6();
        D0 = M.R8(A0 + 1);
        byte v = RB(0xD81A);
        WB(0xD81A, v & 0x7F);
        if ((v & 0x80) == 0)
        {
            if (RW(0x5E58) != 0) throw new NoTraducido(0xC16FBA, "nota sin bit 7 con $5E58 != 0 (mascaras $CFB8)");
        }
        else
        {
            WW(0xD820, D0);                                         // C16FD0
            if (Wd(D0) != 0) throw new NoTraducido(0xC17002, "nota ON con (N+7) != 0 (bucle por bits de $D820)");
            if (M.R16(A2 + 4) == 0xFFFF) return;                    // C16FD6
        }
        D2 = SetB(D2, M.R8(A2 + 0x32) & 0x30u);                       // C16FE0
        if ((byte)D2 == 0x30) return;
        if ((byte)D5 == 0 && (byte)D2 == 0x20) return;
        Sub_C171FE();
    }

    /// <summary>Solo pruebas: entra en C16F86 con D2 (estado de RAM = volcado MAME en ese punto) y sigue como la tarea
    /// (C177F6 al volver al bucle).</summary>
    public void PruebaTipo0(uint d2)
    {
        D2 = d2;
        keyOnsCapaPasada = 0;
        try { Tipo0_C16F86(); Bucle_C16F0E(); }                    // vuelta a C16F0E (incluye trap #8/#5 de capas, 00012)
        catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0xFB54, e.Message)); }
    }

    /// <summary>C17028: mensaje tipo 2 = nota OFF. Busca en la lista sonando $D848 la voz cuyo (E,A4) es el nodo A5.</summary>
    void Tipo2_C17028()
    {
        Gancho?.Invoke(0xC17028);
        WB(0xD81A, 0x60);
        WL(0xD81E, D2);
        D5 = RB(0xD81E);
        Sub_C177E6();
        Sub_C1925A();
        for (A4 = Sx16(RW(0xD848)); Wd(A4) != 0xD848;)                    // C17040..C170BC
        {
            if (Sx16(M.R16(A4 + 0xE)) != A5) { A4 = Sx16(M.R16(A4)); continue; }   // C170BA
            D0 = SetB(D0, M.R8(A2 + 0x32) & 0xC0u);                        // C17050
            if ((byte)D0 == 0x40) M.W16(A4 + 0xA, A4 + 0xA6);
            WB(0xD81A, M.R8(A4 + 8));                                       // C17066
            if (M.R8(A2 + 0x16) != 0) throw new NoTraducido(0xC17080, "nota OFF con (16,A2) != 0 (sostenido de canal)");
            uint a5 = A5, sig = Sx16(M.R16(A4));                            // C17072 push A5, (A4)
            Sub_C17710();
            A4 = sig; A5 = a5;
        }
    }

    /// <summary>C17710: liberacion de la voz A4 por nota OFF: (C,A4)==C -> D; si no, (15,A4)==0 -> C178F4 (envolvente a
    /// liberacion) y (C,A4)=6. C17730: la voz pasa de su lista a la lista $D850 (al final, (D852) = ultimo).</summary>
    void Sub_C17710()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17710); /* CIC00092 */
        if (M.R8(A4 + 0xC) == 0xC) M.W8(A4 + 0xC, 0xD);
        else
        {
            D0 = SetB(D0, M.R8(A4 + 0x15));                                 // C17720
            if ((byte)D0 != 0) throw new NoTraducido(0xC17750, "nota OFF con (15,A4) != 0");
            Sub_C178F4();
            M.W8(A4 + 0xC, 6);
        }
        A0 = Sx16(M.R16(A4 + 2));                                           // C17730
        A1 = Sx16(M.R16(A4));
        M.W16(A0, A1);
        M.W16(A1 + 2, A0);
        A0 = Sx16(RW(0xD852));
        A1 = Sx16(M.R16(A0));
        M.W16(A0, A4);
        M.W16(A4 + 2, A0);
        M.W16(A4, A1);
        M.W16(A1 + 2, A4);
    }

    /// <summary>C178F4: A3 = (16,A4); voz de SFX ((7,A4)=4) -> C19824: si (0,A3) bit7 = 0 y la fase (38,A4) != 4C, fuerza la
    /// fase 0 de la envolvente (C1983C con A1 = A4+62, A6 = A4+38: rampa de liberacion); el carry no se usa.</summary>
    void Sub_C178F4()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC178F4); /* CIC00092 */
        A3 = M.R32(A4 + 0x16);
        if (M.R8(A4 + 7) != 4) { Liberar_C17904(); return; }              // voz de musica/capa (00011 paso 9)
        if ((sbyte)M.R8(A3) < 0) return;                                    // C19824
        A6 = A4 + 0x38;
        if (M.R16(A6) == 0x4C) return;
        A1 = A4 + 0x62;
        Fase0_C1983C();
    }

    /// <summary>C1925A: busca el nodo A5 en la lista de notas retenidas $D8A0 ((6,$D8A0) &lt; 0 = vacia).</summary>
    void Sub_C1925A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1925A); /* CIC00092 */
        A1 = 0xFFFFD8A0;
        A3 = Sx16(A5);
        while ((short)M.R16(A1 + 6) >= 0)                                   // C19260 (00015): recorrido de la lista delta
        {
            A5 = Sx16(M.R16(A1));
            if (Sx16(M.R16(A5 + 2)) != A3) { A1 = A5; continue; }           // C192AC
            if ((M.R8(A5 + 4) & 1) != 0)                                    // C19278: queda en la lista, desligado
            {
                M.W16(A5 + 2, M.R16(A3 + 4));
                M.W8(A5 + 2, (byte)(M.R8(A5 + 2) & 0x7F));
                A1 = A5;
                continue;
            }
            M.W16(A1, M.R16(A5));                                           // C19286: sacar y pasar su delta al previo
            D0 = SetW(D0, M.R16(A5 + 6));
            if ((short)Wd(D0) < 0) M.W16(A1 + 6, 0xFFFF);
            else M.W16(A1 + 6, (M.R16(A1 + 6) + Wd(D0)) & 0xFFFF);
            bool b7 = (M.R8(A5 + 4) & 0x80) != 0;
            M.W8(A5 + 4, (byte)(M.R8(A5 + 4) & 0x7F));
            if (b7) throw new NoTraducido(0xC192B4, "C1925A: nodo con (4) bit7 (key-on inmediato de la capa retenida)");
            Trap4();
        }
        A5 = A3;
    }

    /// <summary>C177E6: A2 = canal logico D5 ($5DAA + 2*D5).</summary>
    void Sub_C177E6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC177E6); /* CIC00092 */
        D5 = SetW(D5, D5 + D5);
        A2 = Sx16(M.R16(0x5DAA + Sx16(Wd(D5))));
        D5 = SetW(D5, (uint)((short)Wd(D5) >> 1));
    }

    /// <summary>C171FE: C1725A (instrumento/tecla) y asignacion de voz C173E6 (D829 = 0) + marca de tecla en el canal.</summary>
    void Sub_C171FE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC171FE); /* CIC00092 */
        Sub_C1725A();
        D0 = SetB(D0, M.R8(A1 + 0x32) & 0x30u);
        if ((byte)D0 == 0x30) return;
        D6 = 2;
        A3 = A5 + 0xEC;
        if (RB(0xD829) != 0)
        {
            do                                                      // C17222: capas A5+EC, A5+76, A5+0 (dbra D6)
            {
                D1 = SetB(D1, M.R8(A3 + 0x74));
                if ((byte)D1 == 0) Sub_C172E2();                    // sin retardo: key-on en el acto
                else Sub_C19162();                                  // con retardo: lista delta $D8A0
                A3 -= 0x76;
                D6 = SetW(D6, D6 - 1);
            } while (Wd(D6) != 0xFFFF);
        }
        else Sub_C173E6();
        A1 = Sx16(RW(0xD830));                                      // C1723A
        M.W8(A1 + 0x22, RB(0xD81F));
        if (M.R8(A1 + 0x31) != 4) return;
        WB(0x5DA8, RB(0xD81F));
        WB(0x5DA9, RB(0xD81A));
    }

    /// <summary>C1725A: A1 = canal ($D830), A5 = instrumento, tecla acotada 15..6C ($D822), $D82A/$D82C/$D838/$D829.</summary>
    void Sub_C1725A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1725A); /* CIC00092 */
        D5 = SetW(D5, D5 + D5);
        A1 = Sx16(M.R16(0x5DAA + Sx16(Wd(D5))));
        D5 = SetW(D5, (uint)((short)Wd(D5) >> 1));
        WW(0xD830, A1);
        A5 = M.R32(A1);
        D1 = RB(0xD81F);
        D1 = SetB(D1, D1 + M.R8(A1 + 0x35));
        WB(0xD82E, D1);
        if ((sbyte)(byte)D1 < 0x15) D1 = SetW(D1, 0x15);
        else if ((short)Wd(D1) > 0x6C) D1 = SetW(D1, 0x6C);
        WW(0xD822, D1);
        A0 = A1 + 0x20;
        WW(0xD82A, A0);
        D0 = SetB(D0, (uint)(M.R8(A1 + 0x32) >> 6));
        if ((byte)D0 == 0) WW(0xD82C, 0xD86A);
        else
        {
            D0 = SetB(D0, D0 - 2);
            if ((byte)D0 == 0) { A0 = A2 + 0x1E; WW(0xD82C, A0); }
            else WW(0xD82C, RW(0xD824));
        }
        WB(0xD838, M.R8(A1 + 0x22));
        D0 = SetB(D0, (uint)(M.R8(A5 + 0x196) >> 5));
        if ((byte)D0 != 0)
        {
            D0 = SetB(D0, M.R8(A1 + 0x1C));
            if ((byte)D0 == 0) D0 = SetB(D0, (uint)(M.R8(A5 + 0x196) >> 5));
        }
        WB(0xD829, D0);
    }

    // ---------------- asignacion, listas y reset de voz (paso 4) ----------------

    /// <summary>C173E6: zona de tecla del instrumento A5 ($D858 = indice, 14 bytes por zona hasta +154); voz fisica: lista de
    /// la misma tecla $D850 (vacia en SFX) y si no, la primera libre de $D844 -> (97,A4)=40, key-on C192EE, (15,A4)=0.</summary>
    void Sub_C173E6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC173E6); /* CIC00092 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC173F4); CpuCiclos.Bloque(M, 0xC173F4); CpuCiclos.Bloque(M, 0xC173F4); CpuCiclos.Bloque(M, 0xC173FA); CpuCiclos.Bloque(M, 0xC17400); CpuCiclos.Bloque(M, 0xC17402); CpuCiclos.Bloque(M, 0xC17402); CpuCiclos.Bloque(M, 0xC17410); CpuCiclos.Bloque(M, 0xC17424); CpuCiclos.Bloque(M, 0xC17458); CpuCiclos.Bloque(M, 0xC1747C); CpuCiclos.Bloque(M, 0xC17486); CpuCiclos.Bloque(M, 0xC1748A); } /* CIC00101 */
        D0 = SetB(D0, RB(0xD81F));
        A3 = A5;
        A0 = A3 + 0x154;
        WB(0xD858, 0);
        for (;;)
        {
            if (!((sbyte)(byte)D0 < (sbyte)M.R8(A3 + 0xA)) && !((sbyte)(byte)D0 > (sbyte)M.R8(A3 + 0xC))) break;
            WB(0xD858, RB(0xD858) + 1);                             // C17402
            A3 += 0x14;
            if (A3 >= A0) return;
        }
        D6 = SetW(D6, 4);                                           // C17410
        uint d5 = Wd(D5);
        D0 = SetW(D0, RW(0xD822));
        D2 = 0; D7 = 0;
        A0 = 0xFFFFD850;
        A4 = A0;
        for (;;)                                                    // C17424 (00015): voces liberadas de la misma tecla/canal
        {
            A4 = Sx16(M.R16(A4));
            if (A4 == A0) break;
            if ((byte)D0 != M.R8(A4 + 4) || (byte)D5 != M.R8(A4 + 6)) continue;
            D4 = SetW(D4, 0x14);
            Sub_C17936();
            if (Wd(D2) != 0)
            {
                D3 = SetW(D3, A4);
                A4 = Sx16(Wd(D2));
                D4 = SetW(D4, 0xA);
                Sub_C17936();
                D7 = SetW(D7, A4);
                A4 = Sx16(Wd(D3));
            }
            D2 = SetW(D2, A4);
        }
        A4 = Sx16(RW(0xD844));                                      // C17458
        if (Sx16(M.R16(A4)) == A4)
        {
            if (Wd(D2) == 0)
            {
                D1 = SetW(D1, 0x40);
                if (!Sub_C17678()) { D5 = SetW(D5, d5); return; }   // bcs C1748A
            }
            else A4 = Sx16(Wd(D7) != 0 ? Wd(D7) : Wd(D2));          // C17472
        }
        M.W8(A4 + 0x97, 0x40);                                      // C1747C
        Sub_C192EE();
        M.W8(A4 + 0x15, 0);
        D5 = SetW(D5, d5);
    }

    /// <summary>C17936 (00015): liberacion forzada de la voz A4 (misma tecla): A1 = A4+62, D6 = 0, C18EBE con la tasa D4, destino
    /// 8000, fase (38) = 246, (C,A4) = 8, (A,A4) = A4+A6. D6/A0 se reponen (movem.w: extendidos).</summary>
    void Sub_C17936()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17936); /* CIC00092 */
        uint d6 = Wd(D6), a0 = Wd(A0);
        A1 = A4 + 0x62;
        D6 = 0;
        Sub_C18EBE(false);                                          // N = 0 del moveq #0,D6
        M.W16(A1 - 4, 0x8000);
        M.W16(A4 + 0x38, 0x246);
        M.W8(A4 + 0xC, 8);
        A0 = A4 + 0xA6;
        M.W16(A4 + 0xA, A0);
        D6 = Sx16(d6); A0 = Sx16(a0);
    }

    /// <summary>C17670: D1 = (60,A3) &amp; C0 y C17678.</summary>
    bool Sub_C17670()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17670); /* CIC00092 */
        D1 = SetB(D1, M.R8(A3 + 0x60));
        D1 = SetW(D1, Wd(D1) & 0xC0);
        return Sub_C17678();
    }

    /// <summary>C17678 (00015): robo de voz de clase D1: primera con (97) = 0 en $D850 y luego en $D848; con D1 != 0 la primera con
    /// (97) = 40; con D1 != 40 la cabeza de $D850 o de $D848. C176F8: (97,A4) == D1 con (C,A4) bit4 -> falla. true = C limpio (A4 = voz).</summary>
    bool Sub_C17678()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17678); /* CIC00092 */
        Gancho?.Invoke(0xC17678);                                   // 00090 p6 (diagnostico)
        bool Buscar(uint lista, uint clase)
        {
            A0 = lista;
            for (A4 = Sx16(M.R16(A0)); A4 != A0; A4 = Sx16(M.R16(A4)))
                if (M.R8(A4 + 0x97) == clase) return true;
            return false;
        }
        bool hallada = Buscar(0xFFFFD850, 0) || Buscar(0xFFFFD848, 0);
        if (!hallada)
        {
            if ((byte)D1 == 0) return false;                        // C176A4
            D0 = SetB(D0, 0x40);
            hallada = Buscar(0xFFFFD850, 0x40) || Buscar(0xFFFFD848, 0x40);
            if (!hallada)
            {
                if ((byte)D1 == 0x40) return false;                 // C176D8
                Gancho?.Invoke(0xC176DA);                           // 00090 p6: robo de la cabeza de lista (voz ocupada)
                A4 = 0xFFFFD850;
                if (Sx16(M.R16(A4)) != A4) A4 = Sx16(M.R16(A4));
                else
                {
                    A4 = 0xFFFFD848;
                    if (Sx16(M.R16(A4)) == A4) return false;        // C176F6
                    A4 = Sx16(M.R16(A4));
                }
            }
        }
        if (M.R8(A4 + 0x97) == (byte)D1 && (M.R8(A4 + 0xC) & 0x10) != 0) return false;   // C176F8
        return true;
    }

    /// <summary>C1789A: saca la voz A4 de su lista, la inserta al frente de la lista libre $D844 y la resetea (C17A88).</summary>
    void Sub_C1789A()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1789A); /* CIC00092 */
        uint a1 = Wd(A1);
        A0 = Sx16(M.R16(A4 + 2));
        A1 = Sx16(M.R16(A4));
        M.W16(A0, A1);
        M.W16(A1 + 2, A0);
        A0 = 0xFFFFD844;
        A1 = Sx16(M.R16(A0));
        M.W16(A0, A4);
        M.W16(A4 + 2, A0);
        M.W16(A4, A1);
        M.W16(A1 + 2, A4);
        Sub_C17A88();
        A1 = Sx16(a1);
    }

    /// <summary>C17A88: reset de voz. (C,A4)=0; rampas (22,A4)+0/4/100/104 = 0; PAGE; LVOL/RVOL = 0; CR y regs 1..7 =
    /// tabla ROM C17B5C (CR bit2 = voz != 0); ACC = $6E20.l; banco de la voz = 0.</summary>
    void Sub_C17A88()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17A88); /* CIC00092 */
        Gancho?.Invoke(0xC17A88);
        D0 = 0;
        M.W8(A4 + 0xC, 0);
        A0 = Sx16(M.R16(A4 + 0x22));
        M.W32(A0 + 0x100, 0); M.W32(A0, 0); A0 += 4;
        M.W32(A0 + 0x100, 0); M.W32(A0, 0); A0 += 4;
        A0 = 0x200000;
        M.W16(A0 + 0x1E, M.R16(A4 + 0xC));
        M.W16(A0 + 0x12, 0);                                        // clr.l ($10,A0): MAME escribe primero la word baja
        M.W16(A0 + 0x10, 0);                                        // (RVOL, luego LVOL: orden CONFIRMADO en la traza de id 1)
        A1 = 0xC17B5C;
        D0 = SetW(D0, M.R16(A1)); A1 += 2;
        D0 = M.R8(A4 + 0xD) == 0 ? D0 & ~4u : D0 | 4u;
        M.W16(A0, D0); A0 += 2;
        for (int i = 0; i < 7; i++) { M.W16(A0, M.R16(A1)); A0 += 2; A1 += 2; }
        D0 = 0;
        M.W32(0x200014, RL(0x6E20));
        D1 = M.R8(A4 + 0xD);
        A1 = 0x300001;
        D1 = SetW(D1, D1 << 1);
        M.W8(A1 + Sx16(Wd(D1)), (byte)D0);
    }

    /// <summary>00024 D1: registros del ES5505 tras el arranque del juego (init de la tarea, no traducida: estado de la RAM
    /// semilla). Equivale a C17A88 sobre las 32 voces (CR y regs 1..5 de la tabla ROM C17B5C, CR bit2 = voz != 0,
    /// ACC = $6E20.l, LVOL/RVOL = 0) mas K1/K2 = 0 y ACT = 1F, como el snapshot "S E" de MAME (identico en todos los ids,
    /// sha a9265264..). Clave pagina*16+reg (formato de <see cref="Bus.SembrarEs5505"/>).</summary>
    public Dictionary<int, ushort> EstadoChipArranque()
    {
        var s = new Dictionary<int, ushort>();
        uint acc = M.R32(0x6E20);
        for (int v = 0; v < 32; v++)
        {
            int k = v * 16;
            ushort cr = M.R16(0xC17B5C);
            s[k] = (ushort)(v == 0 ? cr & ~4 : cr | 4);
            for (int r = 1; r <= 5; r++) s[k + r] = M.R16(0xC17B5C + 2 * (uint)r);
            s[k + 6] = 0; s[k + 7] = 0; s[k + 8] = 0; s[k + 9] = 0;
            s[k + 10] = (ushort)(acc >> 16); s[k + 11] = (ushort)acc;
        }
        s[0x40 * 16 + 13] = 0x1F;
        return s;
    }

    // ---------------- key-on (paso 5) ----------------

    /// <summary>C192EE: key-on de la voz A4 (A3 = zona de tecla, A2 = canal, A5 = instrumento, D5 = canal, D6 = tipo).
    /// Programa la envolvente (fase 0), afinacion, muestra (tabla $6E1C), FC, paneo, filtro, volumen y escribe el ES5505
    /// (C196B0..C196F4); deja la voz en la lista $D84C para que C177F6 la arranque.</summary>
    void Sub_C192EE()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC192EE); /* CIC00092 */
        Gancho?.Invoke(0xC192EE);
        uint a5 = A5;
        Sub_C17964();
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC193AC); CpuCiclos.Bloque(M, 0xC193D6); CpuCiclos.Bloque(M, 0xC193F6); CpuCiclos.Bloque(M, 0xC19424); CpuCiclos.Bloque(M, 0xC19430); CpuCiclos.Bloque(M, 0xC19450); CpuCiclos.Bloque(M, 0xC1954A); CpuCiclos.Bloque(M, 0xC19596); CpuCiclos.Bloque(M, 0xC195C4); CpuCiclos.Bloque(M, 0xC19634); CpuCiclos.Bloque(M, 0xC19650); CpuCiclos.Bloque(M, 0xC19664); CpuCiclos.Bloque(M, 0xC196D4); } /* CIC00101 */
        M.W16(A4 + 4, RW(0xD822));
        M.W8(A4 + 8, RB(0xD81A));
        M.W16(A4 + 0x8C, RW(0xD82A));
        M.W16(A4 + 0xE, RW(0xD81C));
        D0 = SetB(D0, RB(0xD81E));
        M.W8(A4 + 5, (byte)D0);
        M.W8(A4 + 6, (byte)D5);
        M.W8(A4 + 7, (byte)D6);
        M.W32(A4 + 0x16, A3);
        M.W16(A4 + 0x10, A2);
        M.W8(A4 + 0x15, 0);
        // envolvente, fase 0 (C19328..C193AC)
        D7 = 0;
        A6 = A4 + 0x38;
        A1 = A4 + 0x62;
        A0 = 0xC08C6C;
        D0 = SetB(D0, M.R8(A3 + 0x12));
        D0 = SetW(D0, D0 & 0xC0);
        D0 = SetW(D0, D0 + D0);
        D0 = SetB(D0, D0 + M.R8(A4 + 8));
        D1 = SetW(D1, 0x80);
        D1 = SetB(D1, D1 - M.R8(A0 + Sx16(Wd(D0))));
        D7 = SetB(D7, M.R8(A3 + 8));
        D7 = SetW(D7, D7 & 0xF0);
        D7 = SetB(D7, (uint)((byte)D7 >> 1));
        uint t = (byte)D7;
        D7 = SetB(D7, (uint)((byte)D7 >> 4));
        D7 = SetB(D7, D7 | t);
        D1 = Wd(D1) * Wd(D7);
        D0 = SetW(D0, 0x4000);
        D0 = SetW(D0, D0 - D1);
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 6));
        D1 = SetB(D1, M.R8(A3 + 0x10));
        D1 = SetW(D1, D1 & 0x7F);
        D1 = Wd(D1) * Wd(D0);
        M.W16(A1 - 8, D1);
        D6 = SetW(D6, D1);
        M.W16(A1 - 4, D6);
        D4 = SetB(D4, M.R8(A3));
        D4 = SetW(D4, D4 & 0x7F);
        D4 = SetW(D4, D4 + D4);
        A0 = 0xC089DC;
        D6 = 0;
        D6 = SetW(D6, D6 - M.R16(A0 + Sx16(Wd(D4))));
        D6 = Sx16(D6);
        M.W16(A1 - 6, 0x7FFF);
        M.W16(A1 - 2, 0);
        M.W32(A1 - 0xC, D6);
        M.W16(A6, 0);
        if ((int)M.R32(A1 - 0xC) <= 0) M.W16(A1 - 4, (uint)(M.R16(A1 - 4) ^ 0x8000));
        D0 = SetW(D0, RW(0xD866));                                  // C193B2: K1 -= $D866 (RMW del chip)
        M.W16(0x20000E, (uint)(M.R16(0x20000E) - Wd(D0)));
        // afinacion (C193BC..C19408)
        if ((sbyte)M.R8(A3 + 2) < 0)
        {
            D0 = RB(0xD81F);
            D0 = SetB(D0, D0 - M.R8(A3 + 0xA));
            D0 = SetB(D0, D0 + 0x3C);
            D1 = SetW(D1, RW(0xD816));
        }
        else { D0 = SetW(D0, 0x3C); D1 = SetW(D1, 0); }
        A1 = Sx16(M.R16(A4 + 0x8C));                                // C193DC
        D0 = SetB(D0, D0 + M.R8(A1 + 0x15));
        int b1 = (sbyte)(byte)D0, b2 = (sbyte)M.R8(A3 + 6), sum = b1 + b2;
        D0 = SetB(D0, (uint)sum);
        if ((sbyte)(byte)D0 >= 0) D0 = SetW(D0, D0 << 8);           // bpl -> C193F6 asl.w #8
        else if (sum >= -128 && sum <= 127) D0 = 0;                 // bvc -> moveq #0
        else D0 = SetW(D0, 0x7F00);
        D0 = SetB(D0, M.R8(A3 + 8));                                // C193F8
        D0 = SetW(D0, D0 & 0xFF0F);
        D0 = SetB(D0, (uint)((byte)D0 << 4));
        D0 = SetW(D0, D0 + D1);
        WW(0xD834, D0);
        M.W16(A4 + 0x9A, D0);
        // muestra (C1940C..C1947C)
        D0 = SetB(D0, M.R8(A3 + 4));
        D0 = SetW(D0, D0 & 0x7F);
        M.W8(A4 + 0xA2, 0x0E);
        D1 = SetW(D1, (uint)(M.R8(A5 + 0x15C) << 8 | M.R8(A5 + 0x15E)));
        if (Wd(D1) != 0x5845) throw new NoTraducido(0xC1945A, "instrumento sin firma XE (tabla C1C1E0)");
        D1 = (uint)(M.R8(A5 + 0x154) << 24 | M.R8(A5 + 0x156) << 16 | M.R8(A5 + 0x158) << 8 | M.R8(A5 + 0x15A));
        D2 = SetB(D2, RB(0xD858));
        if ((D1 & (1u << (int)(D2 & 31))) == 0) throw new NoTraducido(0xC1945A, "zona sin bit en la mascara (154,A5)");
        D2 = SetB(D2, M.R8(A5 + 0x160));
        A0 = 0x6E1C;
        D1 = 0;
        do
        {
            if (M.R8(A0) == (byte)D2) { M.W8(A4 + 0xA2, (byte)D1); A6 = Sx16(M.R16(A0 + 2)); }
            if (CpuCiclos.Presupuesto) { bool ig = M.R8(A0) == (byte)D2; CpuCiclos.Bloque(M, 0xC1943A, !ig); if (ig) CpuCiclos.Bloque(M, 0xC1943E); } /* CIC00101 */
            A0 += 8;
            D1 = SetW(D1, D1 + 1);
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC19446, Wd(D1) < 0x10); /* CIC00101 */
        } while (Wd(D1) < 0x10);
        D0 = Wd(D0) * 0xE;
        A6 += Sx16(M.R16(A6 + 2 + Sx16(Wd(D0))));
        D0 = SetB(D0, RB(0xD834));                                  // C1946C
        while ((byte)D0 > M.R8(A6 + 5)) A6 += 0xE;
        M.W32(A4 + 0x1A, A6);
        // FC (C19480..C194D6)
        D0 = SetW(D0, (uint)(M.R16(A4 + 0x9A) + M.R16(A6)));
        if ((short)Wd(D0) >= 0)
        {
            // C194B0: afinacion >= 0: tope 5400; D1 = restas de C00 hasta < 0 (desde -1); FC = C0A46C[resto/2 negativo] << D1
            if ((short)Wd(D0) > 0x5400) D0 = SetW(D0, 0x5400);
            D1 = 0xFFFFFFFF;
            do { D1 = SetW(D1, D1 + 1); D0 = SetW(D0, D0 - 0xC00); if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC194BC, (short)Wd(D0) >= 0); /* CIC00101 */ } while ((short)Wd(D0) >= 0);
            D0 = SetW(D0, (uint)((short)Wd(D0) >> 1));
            D0 = SetW(D0, D0 & 0xFFFE);
            D0 = SetW(D0, M.R16(0xC0A46C + Sx16(Wd(D0))));
            D0 = SetW(D0, Wd(D0) << (int)(D1 & 63));
        }
        else
        {
            if ((short)Wd(D0) < unchecked((short)0xB800)) D0 = SetW(D0, 0xB800);
            D1 = SetW(D1, 0);
            if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC19488); CpuCiclos.Bloque(M, 0xC19492); } /* CIC00101 */
            do { D1 = SetW(D1, D1 + 1); D0 = SetW(D0, D0 + 0xC00); if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC19494, (short)Wd(D0) < 0); /* CIC00101 */ } while ((short)Wd(D0) < 0);
            D0 = SetW(D0, Wd(D0) >> 1);
            D0 = SetW(D0, D0 & 0xFFFE);
            D0 = SetW(D0, M.R16(0xC09E6C + Sx16(Wd(D0))));
            if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC1949C); /* CIC00101 */
            D0 = SetW(D0, Wd(D0) >> (int)(D1 & 63));
        }
        M.W16(A4 + 0x7A, D0);                                       // C194D6
        M.W16(A4 + 0x86, 0);
        D0 = SetW(D0, RW(0xD866));
        M.W16(0x20000E, (uint)(M.R16(0x20000E) - Wd(D0)));
        if ((M.R8(A4 + 0xC) & 0x10) != 0)
        {
            // C194F0 (00016): voz robada en liberacion: segunda resta de $D866 a K1, STOP1, banco 0, ACC = ($6E20).l, bclr #4
            D0 = SetW(D0, RW(0xD866));
            M.W16(0x20000E, (uint)(M.R16(0x20000E) - Wd(D0)));
            Silenciar_C17E0E();
            M.W8(A4 + 0xC, (byte)(M.R8(A4 + 0xC) & ~0x10));
        }
        // paneo y modo (C19526..C195A2)
        D6 = SetW(D6, 0xC00);
        A0 = Sx16(M.R16(A4 + 0x8C));
        D1 = SetB(D1, M.R8(A0 + 6));
        if ((byte)D1 != 0x80)
        {
            D1 = SetB(D1, (uint)((sbyte)(byte)D1 >> 1));             // C1954A asr.b #1 / add.b #$40 (paneo del canal, 00014)
            D1 = SetB(D1, D1 + 0x40);
        }
        else
        {
            D1 = SetB(D1, M.R8(A3 + 0x12));
            D1 = SetW(D1, D1 & 0xF);
            D1 = SetW(D1, D1 ^ 8);
            D2 = SetW(D2, D1);
            D1 = SetW(D1, D1 << 3);
        }
        A5 = 0xC08B6C;                                              // C19550
        D2 = M.R8(A5 + Sx16(Wd(D1)));
        D1 = SetB(D1, (uint)-(int)(byte)D1);
        D1 = SetB(D1, D1 + 0x7F);
        D1 = SetB(D1, M.R8(A5 + Sx16(Wd(D1))));
        M.W16(A4 + 0x9E, D1);
        M.W16(A4 + 0xA0, D2);
        D2 = SetB(D2, M.R8(A0 + 0x11));
        if ((byte)D2 == 5) D2 = SetW(D2, 0x300);                    // C1957E moveq #3 + truco de pila + and #300
        else if ((byte)D2 >= 3) D2 = SetW(D2, (M.R8(A3 + 0x12) & 0x30u) << 4);   // C1958A (00015)
        else D2 = SetW(D2, ((D2 & 0xFF) << 8) & 0x300);             // C19596 move.b D2,-(A7) / move.w (A7)+,D2 / and #300
        D2 = SetW(D2, D2 + 0x100);
        D6 = SetW(D6, D6 | Wd(D2));
        // filtro (C195A4..C195F4)
        D0 = SetB(D0, M.R8(A3 + 0xE));
        D0 = SetW(D0, D0 & 0xF);
        D0 = (uint)((short)Wd(D0) * (short)M.R16(A4 + 8));
        D0 <<= 7;
        D0 = Swap(D0);
        D1 = M.R8(A3 + 0xE);
        D1 = SetW(D1, D1 << 2);
        D0 = SetW(D0, D0 + D1);
        if ((short)Wd(D0) < 0) D0 = 0;
        else
        {
            D0 = SetW(D0, D0 + D0);
            if (Wd(D0) > 0x7FE) D0 = SetW(D0, 0x7FE);
        }
        D4 = SetW(D4, M.R16(0xC08E6C + Sx16(Wd(D0))));
        D4 = SetW(D4, D4 << 4);
        M.W16(A4 + 0x80, D4);
        A6 = Sx16(M.R16(A4 + 0x22));
        M.W16(A6 + 0x106, D4);
        M.W16(A6 + 0x102, 0);
        M.W16(A4 + 0x88, D4);
        M.W16(A6 + 0x104, D4);
        M.W16(A6 + 0x100, 0);
        Sub_C1978E();
        M.W16(A6 + 4, D1);
        M.W16(A6, 0);
        M.W16(A6 + 6, D2);
        M.W16(A6 + 2, 0);
        A0 = 0xFFFFD886;
        M.W16(0x20001E, M.R16(A4 + 0xC));
        M.W16(A0, D4); M.W16(A0 + 2, D4); M.W16(A0 + 4, D1); M.W16(A0 + 6, D2); A0 += 8;
        // direcciones de la muestra (C19620..C196A4)
        A6 = M.R32(A4 + 0x1A);
        D0 = SetB(D0, M.R8(A3 + 4) & 0x7Fu);
        if ((byte)D0 >= 0x54) throw new NoTraducido(0xC19666, "tecla de zona >= 54 (muestra en bucle)");
        D4 = M.R32(A6 + 6);
        D5 = M.R32(A6 + 0xA);
        if ((M.R8(A3 + 4) & 0x80) != 0) throw new NoTraducido(0xC19644, "(4,A3) bit7 (modo 43)");
        D0 = M.R8(A6 + 9);
        D6 = SetB(D6, M.R8(0xC0A734 + D0));
        D3 = M.R32(A6 + 2);
        D0 = M.R8(A4 + 0xA2);                                       // C19692
        bool c = (D0 & 1) != 0;
        D0 = SetB(D0, (uint)((byte)D0 >> 1));
        if (c) { D3 |= 1u << 28; D4 |= 1u << 28; D5 |= 1u << 28; }
        // escrituras al chip (C196A8..C196F4)
        D7 = M.R8(A4 + 0xD);
        M.W8(0x300001 + Sx16(Wd(D7) << 1), (byte)D0);
        A0 = 0x200000;
        M.W16(A0 + 0x1E, D7);
        D6 = (byte)D7 == 0 ? D6 & ~4u : D6 | 4u;
        M.W16(A0, D6);
        M.W32(A0 + 4, D4);
        M.W32(A0 + 8, D5);
        M.W32(A0 + 0x14, D3);
        M.W16(A0, D6);
        M.W32(A0 + 0xC, RL(0xD886));
        M.W32(A0 + 0x10, RL(0xD88A));
        M.W16(A0 + 2, M.R16(A4 + 0x7A));
        // lista: A4 pasa al final de $D84C (C196FA..C19714)
        A0 = Sx16(M.R16(A4 + 2));
        A1 = Sx16(M.R16(A4));
        M.W16(A0, A1);
        M.W16(A1 + 2, A0);
        A0 = Sx16(RW(0xD84E));
        A1 = Sx16(M.R16(A0));
        M.W16(A0, A4);
        M.W16(A4 + 2, A0);
        M.W16(A4, A1);
        M.W16(A1 + 2, A4);
        Gancho?.Invoke(0xC1971A);
        A5 = a5;
    }

    /// <summary>C17964: si las rampas de volumen de la voz estan bajas (&lt;= 9600): (C,A4)=02, $D866=0; PAGE; K1 = (106,(22,A4))
    /// - $D866 (C179C2).</summary>
    void Sub_C17964()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC17964); /* CIC00092 */
        Gancho?.Invoke(0xC17964);                                   // 00090 p6 (diagnostico)
        A0 = Sx16(M.R16(A4 + 0x22));
        if (M.R16(A0 + 4) > 0x9600 || M.R16(A0 + 6) > 0x9600)
        {
            // C17978 (00015): voz robada con volumen alto: rampa de salida y K1 reducido por $D866
            M.W16(A0 + 0x102, 0);
            M.W16(A0 + 0x100, M.R16(A0 + 0x104) > 0xE000 ? 0xF800u : 0);
            M.W32(A0, 0);
            D0 = SetW(D0, M.R16(A0 + 0x106));
            bool cs = Wd(D0) < 0x2000;
            D0 = SetW(D0, D0 - 0x2000);
            if (cs) WW(0xD866, 0);
            else { D0 = SetW(D0, Wd(D0) >> 2); WW(0xD866, D0); }
            M.W8(A4 + 0xC, 0x12);
        }
        else
        {
            M.W8(A4 + 0xC, 2);
            WW(0xD866, 0);
        }
        M.W16(0x20001E, M.R16(A4 + 0xC));
        A0 = Sx16(M.R16(A4 + 0x22));                                // C179C2
        D0 = SetW(D0, M.R16(A0 + 0x106));
        D0 = SetW(D0, D0 - RW(0xD866));
        M.W16(A0 + 0x106, D0);
        M.W16(0x20000E, D0);
    }

    /// <summary>C1978E: volumen L/R en formato log del ES5505 (tabla C08BEC): velocidad + volumen de canal + (14,A2) + paneo
    /// (9E/A0,A4) + envolvente (5A,A4) -> D1 (L), D2 (R).</summary>
    void Sub_C1978E()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1978E); /* CIC00092 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC197A6); CpuCiclos.Bloque(M, 0xC197C6); CpuCiclos.Bloque(M, 0xC197CA); CpuCiclos.Bloque(M, 0xC197E6); CpuCiclos.Bloque(M, 0xC197EA); CpuCiclos.Bloque(M, 0xC197FA); CpuCiclos.Bloque(M, 0xC19808); CpuCiclos.Bloque(M, 0xC19814); CpuCiclos.Bloque(M, 0xC19822); } /* CIC00101 */
        A5 = 0xC08BEC;
        A0 = Sx16(M.R16(A4 + 0x8C));
        if (M.R8(A0 + 0x11) == 4) WB(0xD8C6, 0x80);
        D0 = M.R8(A0);
        D0 = SetB(D0, M.R8(A5 + Sx16(Wd(D0))));
        A0 = Sx16(M.R16(A2 + 0xE));
        D1 = M.R8(A0 + 0x20);
        D1 = SetB(D1, M.R8(A5 + Sx16(Wd(D1))));
        D0 = SetW(D0, D0 + D1);
        D1 = M.R8(A2 + 0x14);
        if ((byte)D1 != 0) D1 = SetB(D1, D1 + 0x7F);
        D1 = SetW(D1, D1 + D0);
        D2 = SetW(D2, D1);
        D1 = SetW(D1, D1 + M.R16(A4 + 0x9E));
        D2 = SetW(D2, D2 + M.R16(A4 + 0xA0));
        D1 = SetW(D1, D1 << 2);
        D2 = SetW(D2, D2 << 2);
        D0 = SetW(D0, M.R16(A4 + 0x5A));
        D0 = SetW(D0, (uint)((short)Wd(D0) >> 5));
        if ((sbyte)M.R8(A3 + 0x10) < 0) D0 = SetW(D0, D0 + 0xA8);
        D1 = SetW(D1, D1 + D0);
        D2 = SetW(D2, D2 + D0);
        D1 = VolLog(D1);
        D2 = VolLog(D2);
    }

    /// <summary>C197EE..C19806: v - FA0 &lt;= 0 -> FF0; si no (v-FA0)*30 + FF0 con saturacion a FFF0 (mulu deja 32 bits).</summary>
    static uint VolLog(uint d)
    {
        bool gt = (short)Wd(d) > 0xFA0;
        d = SetW(d, d - 0xFA0);
        if (!gt) return SetW(d, 0xFF0);
        d = Wd(d) * 0x30;
        uint s = Wd(d) + 0xFF0;
        return s > 0xFFFF ? SetW(d, 0xFFF0) : SetW(d, s);
    }

    // ---------------- arranque de voces y tarea de envolventes (paso 8) ----------------

    /// <summary>C177F6: arranca las voces de $D84C (PAGE; CR &amp;= FFFC salvo (C,A4) bit4, lectura-modificacion-escritura del
    /// chip), las reinserta en el anillo de servicio ($D85A, enlaces +24/+26) delante de la voz en turno y pasa la lista
    /// $D84C al final de la lista sonando $D848.</summary>
    void Sub_C177F6()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC177F6); /* CIC00092 */
        if (CpuCiclos.Presupuesto) { CpuCiclos.Bloque(M, 0xC17800); CpuCiclos.Bloque(M, 0xC17800); CpuCiclos.Bloque(M, 0xC17806); CpuCiclos.Bloque(M, 0xC17814); CpuCiclos.Bloque(M, 0xC17818); CpuCiclos.Bloque(M, 0xC1781C); CpuCiclos.Bloque(M, 0xC17820); CpuCiclos.Bloque(M, 0xC17820); CpuCiclos.Bloque(M, 0xC17826); CpuCiclos.Bloque(M, 0xC17842); CpuCiclos.Bloque(M, 0xC17846); CpuCiclos.Bloque(M, 0xC1785A); CpuCiclos.Bloque(M, 0xC17872); CpuCiclos.Bloque(M, 0xC1787C); CpuCiclos.Bloque(M, 0xC17898); } /* CIC00101 */
        A4 = Sx16(RW(0xD84C));
        A0 = 0x200000;
        for (; A4 != 0xFFFFD84C; A4 = Sx16(M.R16(A4)))
        {
            M.W16(A0 + 0x1E, M.R16(A4 + 0xC));
            if ((M.R8(A4 + 0xC) & 0x10) == 0) M.W16(A0, (uint)(M.R16(A0) & 0xFFFC));
        }
        for (A4 = Sx16(RW(0xD84C)); A4 != 0xFFFFD84C; A4 = Sx16(M.R16(A4)))   // C1781C
        {
            A1 = Sx16(M.R16(A4 + 0x24));
            A0 = Sx16(M.R16(A4 + 0x26));
            M.W16(A0 + 0x24, A1);
            M.W16(A1 + 0x26, A0);
            if (A4 == Sx16(RW(0xD85A))) WW(0xD85A, A1);
            else A1 = Sx16(RW(0xD85A));
            if ((M.R8(A4 + 0xC) & 0x10) != 0)
            {
                // C1784E (00016): voz con key-on diferido (C18380): se inserta 4 nodos mas adelante en el anillo +24
                D0 = SetW(D0, 3);
                do { A1 = Sx16(M.R16(A1 + 0x24)); D0 = SetW(D0, D0 - 1); } while (Wd(D0) != 0xFFFF);
            }
            A0 = Sx16(M.R16(A1 + 0x26));                            // C1785A
            M.W16(A0 + 0x24, A4);
            M.W16(A1 + 0x26, A4);
            M.W16(A4 + 0x24, A1);
            M.W16(A4 + 0x26, A0);
        }
        A3 = 0xFFFFD84C;                                            // C17872
        A4 = Sx16(M.R16(A3));
        if (A4 == A3) return;
        A0 = Sx16(RW(0xD84A));
        A1 = Sx16(M.R16(A0));
        M.W16(A0, A4);
        M.W16(A4 + 2, A0);
        A4 = Sx16(M.R16(A3 + 2));
        M.W16(A4, A1);
        M.W16(A1 + 2, A4);
        M.W16(A3, A3);
        M.W16(A3 + 2, A3);
    }

    /// <summary>Llamadas a C19DF4 (jsr cada 12 ranuras de FB80: efectos del ES5510, E4) que el nativo omite.</summary>
    public int OmitidasEs5510;

    /// <summary>C10DA0 (parte de la IRQ del contador DUART, 1 ms): baja el temporizador (12,TCB) de cada tarea FB12..FB80 y la
    /// despierta (bclr #0 de (2,TCB)) al llegar a su objetivo (14,TCB); $14F cuenta 10 ticks para los temporizadores FB96.</summary>
    void Sub_C10DA0()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC10DA0); /* CIC00092 */
        for (uint a = 0xFFFFFB12; a < 0xFFFFFB96; a += 0x16)
        {
            if (a == TcbFB54 && ticksDiferidosFB54 > 0) { ticksDiferidosFB54--; continue; }   // toque R (00013 paso 2)
            if (CpuCiclos.Presupuesto && (a + 0x16 >= 0xFFFFFB96)) CpuCiclos.Bloque(M, 0xC10DC2); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (a + 0x16 < 0xFFFFFB96)) CpuCiclos.Bloque(M, 0xC10DC2, true); /* CIC00101 */
            uint d1 = M.R16(a + 0x12);
            if (CpuCiclos.Presupuesto && (d1 != 0)) CpuCiclos.Bloque(M, 0xC10DAC); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (d1 == 0)) CpuCiclos.Bloque(M, 0xC10DAC, true); /* CIC00101 */
            if (d1 == 0) continue;
            d1 = (d1 - 1) & 0xFFFF;
            M.W16(a + 0x12, d1);
            if (CpuCiclos.Presupuesto && (d1 > M.R16(a + 0x14))) CpuCiclos.Bloque(M, 0xC10DB2, true); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (d1 <= M.R16(a + 0x14))) CpuCiclos.Bloque(M, 0xC10DBE); /* CIC00101 */
            if (CpuCiclos.Presupuesto && (d1 <= M.R16(a + 0x14))) CpuCiclos.Bloque(M, 0xC10DB2); /* CIC00101 */
            if (d1 <= M.R16(a + 0x14)) M.W8(a + 2, (byte)(M.R8(a + 2) & 0xFE));
        }
        WB(0x14F, RB(0x14F) + 1);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10E1E); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10E18); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10E14); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10E0E); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10E06); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (RB(0x14F) >= 0xA)) CpuCiclos.Bloque(M, 0xC10DCC); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (RB(0x14F) < 0xA)) CpuCiclos.Bloque(M, 0xC10DCC, true); /* CIC00101 */
        if (RB(0x14F) < 0xA) return;
        WB(0x14F, 0);
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10DFC); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10DE0, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto) CpuCiclos.Bloque(M, 0xC10DD8); /* CIC00101 */
        for (uint a = 0xFFFFFB96; a < 0xFFFFFBB0; a += 0x1A)
            if (M.R16(a + 0x14) != 0) throw new NoTraducido(0xC10DE6, "temporizador FB96 activo (callback (16,A0))");
    }

    /// <summary>Tarea FB80 (C18B16): si el tick la desperto (trap #7 cumplido), sigue en C18C08 y corre una ranura
    /// (C18B4C..C18C06): D88E llamadas a C18360 (servicio de una voz) y D88F a C18F04 (rampas), segun las tablas
    /// C1A562/C1A56E/C1A57A indexadas por la ranura $D890 (0..B).</summary>
    public bool TareaEnvolventes()
    {
        const uint tcb = 0xFFFFFB80;
        if (!ListaFB80()) return false;
        int es0 = M.Es5505.Count;                                   // 00057 paso 4: coste de CPU de la ranura
        try
        {
            D0 = SetW(D0, RW(0xD892));                              // C18C08
            D0 = SetW(D0, D0 - M.R16(tcb + 0x12));
            WW(0xD894, D0);
            WW(0xD892, RW(0xD892) - 1);
            WW(0xD890, RW(0xD890) + 1);
            if ((short)RW(0xD890) > 0xB)
            {
                ushort srPrev = SrEsp; SrEsp = 0x0000;              // 00044 toque R: tarea FB80 en modo usuario ($D8B8 = 00 en MAME)
                if (!Sub_C19DF4()) OmitidasEs5510++;                // C18C26 jsr C19DF4 (00044: C1A34E jmp ($D8DC) real; C1A128 omitido)
                SrEsp = srPrev;
                if ((short)RW(0xD892) < 0x64)                       // C18C2C bge C18B48 / C18C36 bra C18B34
                {
                    D0 = SetW(D0, 0x4000);                          // C18B34
                    M.W16(tcb + 0x12, Wd(D0));                      // C18B38 trap #8 (C10C72: (12,($134)) = D0; $134 = FB80)
                    D0 = SetW(D0, 0x4000 - 1);                      // C18B3A/C18B3E
                    WW(0xD892, D0);                                 // C18B40
                    WW(0xD894, 0);                                  // C18B44
                }
                WW(0xD890, 0);                                      // C18B48
            }
            Ranura_C18B4C();
            if (ModeloCpu)                                          // 00066 P5: ranura por tabla C1A57A, C19DF4 en ranura 0, g(voces)
            {
                int d890 = RW(0xD890) & 0xFFFF, voces = VocesSonando(), g = 0;
                foreach (var (umbral, us) in UsFb80Voces) if (voces >= umbral) g = us;
                CpuUs -= UsPaso + UsFb80Base + UsFb80Rampa * (M.R8(0xC1A57A + (uint)d890) - 1) + (d890 == 0 ? UsFb80Df4 : 0) + g;
            }
            D0 = SetW(D0, RW(0xD892));                              // C18C02 trap #7
            M.W16(tcb + 0x14, D0);
            M.W8(tcb + 2, (byte)(M.R8(tcb + 2) | 1));
            if (Wd(D0) >= M.R16(tcb + 0x12)) M.W8(tcb + 2, (byte)(M.R8(tcb + 2) & 0xFE));
            M.W8(tcb + 3, (byte)(M.R8(tcb + 3) | 1));
        }
        catch (NoTraducido e) { Eventos.Add(new Evento("pendiente", e.Addr, 0xFB80, e.Message)); return false; }
        return true;
    }

    /// <summary>FB80 lista para el planificador C10AC4: (2)^(3) bit0 = espera limpia y evento puesto.</summary>
    public bool ListaFB80() => (M.R8(0xFFFFFB82) & 1) == 0 && (M.R8(0xFFFFFB83) & 1) != 0;

    void Ranura_C18B4C()
    {
        A0 = RB(0xD528) != 0 ? 0xC1A56Eu : 0xC1A562u;
        A0 += Sx16(RW(0xD890));
        WB(0xD88E, M.R8(A0));
        Servicio_C18B68();
        WB(0xD88E, RB(0xD88E) - 1);                                 // C18B9A
        A0 = 0xC1A57A + Sx16(RW(0xD890));
        WB(0xD88F, M.R8(A0));
        Sub_C18F04();
        WB(0xD88F, RB(0xD88F) - 1);
        while (RB(0xD88E) != 0) { Servicio_C18B68(); WB(0xD88E, RB(0xD88E) - 1); }
        while (RB(0xD88F) != 0) { Sub_C18F04(); WB(0xD88F, RB(0xD88F) - 1); }
    }

    /// <summary>C18B68/C18BBA: cuenta $D896 (recarga 2/3) y servicio de voz C18360 (C18A2E si la tarea va atrasada).</summary>
    void Servicio_C18B68()
    {
        uint v = (RW(0xD896) - 1u) & 0xFFFF;
        WW(0xD896, v);
        if (v == 0) WW(0xD896, v + (RB(0xD528) != 0 ? 3u : 2u));
        else if ((short)v > 0 && (short)RW(0xD894) > (short)RW(0xD898)) { Sub_C18360(atrasada: true); return; }   // C18A2E
        Sub_C18360();
    }

    /// <summary>C18360: atiende la voz en turno del anillo $D85A (y avanza el anillo). Solo voces de SFX ((7,A4) = 4).</summary>
    /// <remarks>atrasada = C18A2E (00010 paso 1): mismo codigo para voz libre, liberacion (bit4 -> C18380) y SFX (C1971C);
    /// solo difiere la rama de musica (C18A5C, envolvente simplificada).</remarks>
    void Sub_C18360(bool atrasada = false)
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18360); /* CIC00092 */
        A4 = Sx16(RW(0xD85A));
        WW(0xD85A, M.R16(A4 + 0x24));
        D3 = SetB(D3, M.R8(A4 + 0xC));
        if (CpuCiclos.Presupuesto && ((byte)D3 == 0)) CpuCiclos.Bloque(M, 0xC18370); /* CIC00101 */
        if ((byte)D3 == 0) return;
        A3 = M.R32(A4 + 0x16);
        A2 = Sx16(M.R16(A4 + 0x10));
        if ((D3 & 0x10) != 0) { Sub_C18380(); return; }            // C18A4C / C1837E (00016)
        if (M.R8(A4 + 7) != 4)
        {
            if (atrasada) { Sub_C18A5C(); return; }                 // 00014 paso 5
            Sub_C183BE();                                           // voz de musica/capa (00011 paso 8)
            return;
        }
        Sub_C1971C();
    }

    /// <summary>C1971C: envolvente de una voz de SFX. Acumulador (5A,A4) += (56,A4) hasta el limite (5E,A4) (fase siguiente
    /// por la tabla C1983C + (38,A4)); volumen C1978E; incrementos de la rampa de software ((D - actual) / 16, en
    /// (22,A4)+0/2) y lectura del CR del chip: STOP0=1 y STOP1=0 = muestra terminada -> C1789A (reset de la voz).</summary>
    void Sub_C1971C()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC1971C); /* CIC00092 */
        D7 = 0;
        A1 = A4 + 0x56;
        D0 = M.R32(A1); A1 += 4;
        D0 += M.R32(A1);
        M.W32(A1, D0); A1 += 4;
        uint lim = M.R32(A1); A1 += 4;
        if ((int)(D0 - lim) >= 0)
        {
            A6 = A4 + 0x38;
            if ((int)M.R32(A1 - 0xC) <= 0) M.W16(A1 - 4, (uint)(M.R16(A1 - 4) ^ 0x8000));
            M.W32(A1 - 8, M.R32(A1 - 4));
            A0 = 0xC1983C + Sx16(M.R16(A6));
            bool carry = A0 switch
            {
                0xC1983C => Fase0_C1983C(),
                0xC19888 => Fase4C_C19888(),
                0xC198A8 => false,                                  // fase 6C: rts con C=0 (move.l C1973C limpia C)
                _ => throw new NoTraducido(A0, "fase de envolvente de SFX distinta de 0/4C/6C"),
            };
            if (carry) { Sub_C1789A(); return; }
        }
        Sub_C1978E();                                               // C19752
        A6 = Sx16(M.R16(A4 + 0x22));
        D1 = Incremento(D1, M.R16(A6 + 4));
        M.W16(A6, D1);
        D2 = Incremento(D2, M.R16(A6 + 6));
        M.W16(A6 + 2, D2);
        A0 = 0x200000;                                              // C19770
        M.W16(A0 + 0x1E, M.R16(A4 + 0xC));
        D0 = SetW(D0, M.R16(A0));
        if ((D0 & 1) != 0 && (D0 & 2) == 0) Sub_C1789A();
    }

    /// <summary>sub.w m,Dn / roxr.w #1 (X = prestamo) / asr.w #3: (Dn - m) con 17 bits de signo, / 16.</summary>
    static uint Incremento(uint d, uint m)
    {
        uint x = Wd(d) < m ? 1u : 0u;
        uint r = (Wd(d) - m) & 0xFFFF;
        r = x << 15 | r >> 1;
        return SetW(d, (uint)((short)r >> 3));
    }

    /// <summary>C1983C (fase 0 de la envolvente de SFX): nueva rampa = -(7F00 * C089DC[(2,A3)&amp;7F]) * 2 hacia 0; fase = 4C.
    /// Devuelve carry = byte alto del acumulador (5A,A4) == 0 (volumen agotado -> reset).</summary>
    bool Fase0_C1983C()
    {
        D6 = 0;
        M.W16(A1 - 4, D6);
        D4 = SetB(D4, M.R8(A3 + 2));
        D4 = SetW(D4, D4 & 0x7F);
        D4 = SetW(D4, D4 + D4);
        A0 = 0xC089DC;
        D6 = SetW(D6, D6 - 0x7F00);
        D6 = (uint)((short)Wd(D6) * (short)M.R16(A0 + Sx16(Wd(D4))));
        D6 += D6;
        M.W16(A1 - 6, 0);
        M.W16(A1 - 2, 0);
        M.W32(A1 - 0xC, D6);
        if ((int)M.R32(A1 - 0xC) <= 0) M.W16(A1 - 4, (uint)(M.R16(A1 - 4) ^ 0x8000));
        M.W16(A6, 0x4C);
        return M.R8(A1 - 8) == 0;
    }

    /// <summary>C19888 (fase 4C de la envolvente de SFX): word alta de (-C,A1) = 0, (-4,A1).w = 0 (eori 8000 si (-C,A1).l &lt;= 0);
    /// fase = 6C; carry = 1 (reset de la voz C1789A).</summary>
    bool Fase4C_C19888()
    {
        M.W16(A1 - 0xC, 0);
        M.W16(A1 - 4, 0);
        if ((int)M.R32(A1 - 0xC) <= 0) M.W16(A1 - 4, (uint)(M.R16(A1 - 4) ^ 0x8000));
        M.W16(A6, 0x6C);
        return true;
    }

    /// <summary>C18F04: rampa por software de LVOL/RVOL de 21 voces (32 si $D528): PAGE = (C80A+2i), cur += inc en los pares
    /// [inc.l, cur.l] de C60A, escritura long a 0x200010. Cada 4a llamada ($D89E) tambien K2/K1 (pares de C70A -> 0x20000C).</summary>
    void Sub_C18F04()
    {
        if (CpuCiclos.Activo) CpuCiclos.Rut(M, 0xC18F04); /* CIC00092 */
        A0 = 0xFFFFC80A;
        A1 = 0xFFFFC60A;
        A2 = 0x200010;
        A3 = A2 + 0xE;
        D7 = 2;
        uint n = RB(0xD528) != 0 ? 32u : 21u;
        WW(0xD89E, RW(0xD89E) - 1);
        bool filtro = RW(0xD89E) == 0;
        if (filtro) { WW(0xD89E, 4); A4 = A2 - 4; A5 = 0xFFFFC70A; }
        for (uint i = 0; i < n; i++)
        {
            M.W16(A3, M.R16(A0)); A0 += 2;
            D0 = M.R32(A1); A1 += 4;
            D0 += M.R32(A1);
            M.W32(A2, D0);
            M.W32(A1, D0); A1 += 4;
            if (!filtro) continue;
            D1 = M.R32(A5); A5 += 4;
            D1 += M.R32(A5);
            M.W32(A5, D1); A5 += 4;
            M.W32(A4, D1);
        }
        D7 = SetW(D7, 0xFFFF);
        if (CpuCiclos.Presupuesto && (filtro)) CpuCiclos.Bloque(M, 0xC1913E); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro && n == 32)) CpuCiclos.Bloque(M, 0xC19078); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro && n == 32)) CpuCiclos.Bloque(M, 0xC19070); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro && n != 32)) CpuCiclos.Bloque(M, 0xC19070, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro)) CpuCiclos.Bloque(M, 0xC18FEE); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro)) CpuCiclos.Bloque(M, 0xC18FEE, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro)) CpuCiclos.Bloque(M, 0xC18FEE, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (filtro)) CpuCiclos.Bloque(M, 0xC18FE0); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro)) CpuCiclos.Bloque(M, 0xC18FDE); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro && n == 32)) CpuCiclos.Bloque(M, 0xC18F70); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro && n == 32)) CpuCiclos.Bloque(M, 0xC18F6A); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro && n != 32)) CpuCiclos.Bloque(M, 0xC18F6A, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro)) CpuCiclos.Bloque(M, 0xC18F20); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro)) CpuCiclos.Bloque(M, 0xC18F20, true); /* CIC00101 */
        if (CpuCiclos.Presupuesto && (!filtro)) CpuCiclos.Bloque(M, 0xC18F20, true); /* CIC00101 */
    }
}

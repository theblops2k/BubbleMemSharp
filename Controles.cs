using Raylib_cs;

namespace BubbleMemories.Port;

/// <summary>
/// Teclas / botones de cada jugador (solo ventana). Archivo controllers.cfg junto al ejecutable (AppContext.BaseDirectory), lineas "Pn.Clave=Valor"
/// (n = 1..4, claves y valores sin distinguir mayusculas; "#" abre un comentario):
///   Pn.Device=KEYBOARD | JOYSTICK | JOY:<indice>:<nombre>   (JOY:<indice>:<nombre> = mando de Raylib con ese indice 0..3 y nombre (GetGamepadName); si el
///     indice ya no tiene ese nombre se busca otro mando con el mismo nombre; JOYSTICK a secas = mando n-1; direcciones del mando)
///   Pn.Up, Pn.Down, Pn.Left, Pn.Right, Pn.Jump, Pn.Shoot = nombre de KeyboardKey de Raylib (A, F, Up, RightShift, Kp1...) o None  (teclado)
///   Pn.JoyJump, Pn.JoyShoot = nombre de GamepadButton de Raylib (RightFaceDown...)                                              (joystick)
/// Sin archivo (o clave ausente / invalida) rigen los defaults: P1 flechas + A S D F, P2 I + G H J K, P3 flechas izq / der + Shift / Ctrl derechos,
/// P4 numpad 1 / 2 / 5 / 6. Una tecla no puede repetirse entre jugadores en modo teclado (el menu Opciones lo impide; al leer el archivo, la repetida
/// vuelve a su default, o a None si el default tambien esta repetido). Inicio: F1..F4; moneda: F5 / Select del mando 0 (no configurables).
/// Toque del port: P1 en KEYBOARD sigue leyendo ademas el mando 0 (como antes de existir el menu).
/// </summary>
public static class Controles
{
    public const string Archivo = "controllers.cfg";
    public const int Up = 0, Down = 1, Left = 2, Right = 3, Jump = 4, Shoot = 5, NTeclas = 6;
    public static readonly string[] NombreSlot = { "Up", "Down", "Left", "Right", "Jump", "Shoot" };

    public sealed class Jugador
    {
        public bool Joystick;
        public int Pad;                                    // indice de mando de Raylib (0..MaxPads-1) que usa este jugador en modo joystick
        public string PadNombre = "";                      // nombre del mando guardado en el cfg ("" = no se sabe)
        public KeyboardKey[] Teclas = new KeyboardKey[NTeclas];
        public GamepadButton JoyJump = GamepadButton.RightFaceDown, JoyShoot = GamepadButton.RightFaceRight;
    }

    public struct Entrada { public bool Arr, Aba, Izq, Der, B1, B2, Ini; }

    public static readonly Jugador[] J = { new Jugador(), new Jugador(), new Jugador(), new Jugador() };

    public const int MaxPads = 4;

    /// <summary>true si existe controllers.cfg: entonces salto / disparo del mando salen SOLO de JoyJump / JoyShoot (sin pares extra ni mando 0 para P1 con teclado). Sin cfg: comportamiento legado.</summary>
    static bool HayCfg;

    /// <summary>Nombre del mando i (GetGamepadName) en ASCII, sin '#' (comentario del cfg) ni saltos de linea; "" si no hay mando.</summary>
    public static string NombrePad(int i)
    {
        if (!Raylib.IsGamepadAvailable(i)) return "";
        return Limpiar(Raylib.GetGamepadName_(i));
    }

    static string Limpiar(string? n)
    {
        if (n == null) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char c in n.Trim()) sb.Append(c == '#' ? '-' : c < 32 || c > 126 ? '?' : c);
        return sb.ToString();
    }

    /// <summary>Jugador (0..3) en modo joystick que ya usa el mando pad (salvo j), o -1.</summary>
    public static int UsadaPorPad(int pad, int j)
    {
        for (int p = 0; p < 4; p++) if (p != j && J[p].Joystick && J[p].Pad == pad) return p;
        return -1;
    }

    /// <summary>Mando de Raylib que usa hoy el jugador j: su indice si sigue teniendo ese nombre; si no, otro mando con el mismo nombre (no usado por otro jugador); si no, su indice.</summary>
    public static int PadReal(int j)
    {
        var p = J[j];
        if (Raylib.IsGamepadAvailable(p.Pad) && (p.PadNombre.Length == 0 || NombrePad(p.Pad) == p.PadNombre)) return p.Pad;
        if (p.PadNombre.Length > 0)
            for (int i = 0; i < MaxPads; i++)
                if (i != p.Pad && Raylib.IsGamepadAvailable(i) && NombrePad(i) == p.PadNombre && UsadaPorPad(i, j) < 0) return i;
        return p.Pad;
    }

    /// <summary>Al pasar a joystick: toma el primer mando conectado que no use otro jugador (o el del propio jugador si sigue libre).</summary>
    public static void AsignarPad(int j)
    {
        var p = J[j];
        int pad = Raylib.IsGamepadAvailable(p.Pad) && UsadaPorPad(p.Pad, j) < 0 ? p.Pad : -1;
        for (int i = 0; pad < 0 && i < MaxPads; i++) if (Raylib.IsGamepadAvailable(i) && UsadaPorPad(i, j) < 0) pad = i;
        if (pad < 0) { p.PadNombre = ""; return; }         // ninguno conectado: queda el indice, se resuelve al conectarlo
        p.Pad = pad; p.PadNombre = NombrePad(pad);
    }

    /// <summary>Texto del dispositivo para el menu: KEYBOARD, o JOY n NOMBRE (+ " (OFF)" si ese mando no esta conectado).</summary>
    public static string Descripcion(int j)
    {
        var p = J[j];
        if (!p.Joystick) return "KEYBOARD";
        int pad = PadReal(j);
        string n = Raylib.IsGamepadAvailable(pad) ? NombrePad(pad) : p.PadNombre;
        return ("JOY " + pad + (n.Length > 0 ? " " + n : "") + (Raylib.IsGamepadAvailable(pad) ? "" : " (OFF)")).ToUpperInvariant();
    }

    static string Ruta => Path.Combine(AppContext.BaseDirectory, Archivo);

    static Controles() { Cargar(); }

    public static KeyboardKey[] Defaults(int j) => j switch
    {
        0 => new[] { KeyboardKey.Up, KeyboardKey.Down, KeyboardKey.A, KeyboardKey.S, KeyboardKey.F, KeyboardKey.D },
        1 => new[] { KeyboardKey.I, KeyboardKey.Null, KeyboardKey.G, KeyboardKey.H, KeyboardKey.K, KeyboardKey.J },
        2 => new[] { KeyboardKey.Null, KeyboardKey.Null, KeyboardKey.Left, KeyboardKey.Right, KeyboardKey.RightShift, KeyboardKey.RightControl },
        _ => new[] { KeyboardKey.Null, KeyboardKey.Null, KeyboardKey.Kp1, KeyboardKey.Kp2, KeyboardKey.Kp6, KeyboardKey.Kp5 },
    };

    /// <summary>Teclas que el menu no deja asignar: Escape / Tab (menu), F1..F4 (inicio), F5 (moneda), F8 / F9 (pruebas).</summary>
    public static bool Reservada(KeyboardKey k) => k is KeyboardKey.Escape or KeyboardKey.Tab or KeyboardKey.F1 or KeyboardKey.F2 or KeyboardKey.F3
        or KeyboardKey.F4 or KeyboardKey.F5 or KeyboardKey.F8 or KeyboardKey.F9;

    /// <summary>Jugador (0..3) en modo teclado que ya usa la tecla (salvo la casilla j / slot), o -1.</summary>
    public static int UsadaPor(KeyboardKey k, int j, int slot)
    {
        if (k == KeyboardKey.Null) return -1;
        for (int p = 0; p < 4; p++)
        {
            if (J[p].Joystick && p != j) continue;
            for (int s = 0; s < NTeclas; s++) if (!(p == j && s == slot) && J[p].Teclas[s] == k) return p;
        }
        return -1;
    }

    public static void Cargar()
    {
        for (int j = 0; j < 4; j++) { J[j].Joystick = false; J[j].Pad = j; J[j].PadNombre = ""; J[j].Teclas = Defaults(j); J[j].JoyJump = GamepadButton.RightFaceDown; J[j].JoyShoot = GamepadButton.RightFaceRight; }
        HayCfg = false;
        try
        {
            if (!File.Exists(Ruta)) return;
            HayCfg = true;
            foreach (string linea0 in File.ReadAllLines(Ruta))
            {
                string linea = linea0.Split('#')[0];
                int i = linea.IndexOf('=');
                if (i <= 0) continue;
                string clave = linea[..i].Trim(), val = linea[(i + 1)..].Trim();
                if (clave.Length < 4 || (clave[0] != 'P' && clave[0] != 'p') || clave[1] < '1' || clave[1] > '4' || clave[2] != '.') continue;
                var p = J[clave[1] - '1'];
                string c = clave[3..];
                if (c.Equals("Device", StringComparison.OrdinalIgnoreCase))
                {
                    if (val.Equals("JOYSTICK", StringComparison.OrdinalIgnoreCase)) p.Joystick = true;
                    else if (val.Equals("KEYBOARD", StringComparison.OrdinalIgnoreCase)) p.Joystick = false;
                    else if (val.StartsWith("JOY:", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] d = val.Split(':', 3);
                        if (int.TryParse(d[1].Trim(), out int ip) && ip >= 0 && ip < MaxPads) { p.Joystick = true; p.Pad = ip; p.PadNombre = d.Length > 2 ? Limpiar(d[2]) : ""; }
                    }
                    continue;
                }
                if (c.Equals("JoyJump", StringComparison.OrdinalIgnoreCase)) { if (val.Equals("None", StringComparison.OrdinalIgnoreCase)) p.JoyJump = GamepadButton.Unknown; else if (Boton(val) is GamepadButton b) p.JoyJump = b; continue; }
                if (c.Equals("JoyShoot", StringComparison.OrdinalIgnoreCase)) { if (val.Equals("None", StringComparison.OrdinalIgnoreCase)) p.JoyShoot = GamepadButton.Unknown; else if (Boton(val) is GamepadButton b) p.JoyShoot = b; continue; }
                for (int s = 0; s < NTeclas; s++)
                    if (c.Equals(NombreSlot[s], StringComparison.OrdinalIgnoreCase) && Tecla(val) is KeyboardKey k) p.Teclas[s] = k;
            }
        }
        catch (Exception) { }
        // teclas repetidas entre jugadores (modo teclado), en orden P1..P4 / Up..Shoot: la repetida vuelve a su default, o a None
        var vistas = new HashSet<KeyboardKey>();
        for (int j = 0; j < 4; j++)
        {
            if (J[j].Joystick) continue;
            for (int s = 0; s < NTeclas; s++)
            {
                var k = J[j].Teclas[s];
                if (k != KeyboardKey.Null && (vistas.Contains(k) || Reservada(k)))
                {
                    var d = Defaults(j)[s];
                    k = d != KeyboardKey.Null && !vistas.Contains(d) ? d : KeyboardKey.Null;
                    J[j].Teclas[s] = k;
                }
                if (k != KeyboardKey.Null) vistas.Add(k);
            }
        }
    }

    /// <summary>Escribe controllers.cfg completo. Errores de disco: se ignoran.</summary>
    public static void Guardar()
    {
        try
        {
            var l = new List<string> { "# Bubble Memories PC - controllers.cfg (se escribe desde el menu de Opciones, TAB, en cualquier pantalla)" };
            for (int j = 0; j < 4; j++)
            {
                string p = "P" + (j + 1) + ".";
                l.Add(p + "Device=" + (J[j].Joystick ? "JOY:" + J[j].Pad + ":" + J[j].PadNombre : "KEYBOARD"));
                for (int s = 0; s < NTeclas; s++) l.Add(p + NombreSlot[s] + "=" + (J[j].Teclas[s] == KeyboardKey.Null ? "None" : J[j].Teclas[s].ToString()));
                l.Add(p + "JoyJump=" + (J[j].JoyJump == GamepadButton.Unknown ? "None" : J[j].JoyJump.ToString()));
                l.Add(p + "JoyShoot=" + (J[j].JoyShoot == GamepadButton.Unknown ? "None" : J[j].JoyShoot.ToString()));
            }
            File.WriteAllLines(Ruta, l);
            HayCfg = true;
        }
        catch (Exception) { }
    }

    static KeyboardKey? Tecla(string v)
    {
        if (v.Equals("None", StringComparison.OrdinalIgnoreCase)) return KeyboardKey.Null;
        return v.Length > 0 && char.IsLetter(v[0]) && Enum.TryParse(v, true, out KeyboardKey k) && Enum.IsDefined(k) && k != KeyboardKey.Null ? k : null;
    }

    static GamepadButton? Boton(string v) =>
        v.Length > 0 && char.IsLetter(v[0]) && Enum.TryParse(v, true, out GamepadButton b) && Enum.IsDefined(b) && b != GamepadButton.Unknown ? b : null;

    public static string Nombre(KeyboardKey k)
    {
        switch (k)
        {
            case KeyboardKey.Null: return "NONE";
            case KeyboardKey.RightShift: return "R SHIFT";
            case KeyboardKey.LeftShift: return "L SHIFT";
            case KeyboardKey.RightControl: return "R CTRL";
            case KeyboardKey.LeftControl: return "L CTRL";
            case KeyboardKey.RightAlt: return "R ALT";
            case KeyboardKey.LeftAlt: return "L ALT";
            case KeyboardKey.Zero: return "0"; case KeyboardKey.One: return "1"; case KeyboardKey.Two: return "2"; case KeyboardKey.Three: return "3";
            case KeyboardKey.Four: return "4"; case KeyboardKey.Five: return "5"; case KeyboardKey.Six: return "6"; case KeyboardKey.Seven: return "7";
            case KeyboardKey.Eight: return "8"; case KeyboardKey.Nine: return "9";
        }
        string s = k.ToString();
        return (s.StartsWith("Kp") && s.Length > 2 ? "NUM " + s[2..] : s).ToUpperInvariant();
    }

    public static string NombreBoton(GamepadButton b) => b switch
    {
        GamepadButton.Unknown => "NONE",
        GamepadButton.RightFaceDown => "BTN DOWN", GamepadButton.RightFaceRight => "BTN RIGHT", GamepadButton.RightFaceLeft => "BTN LEFT",
        GamepadButton.RightFaceUp => "BTN UP", GamepadButton.LeftTrigger1 => "L1", GamepadButton.RightTrigger1 => "R1",
        GamepadButton.LeftTrigger2 => "L2", GamepadButton.RightTrigger2 => "R2", GamepadButton.LeftThumb => "L STICK", GamepadButton.RightThumb => "R STICK",
        _ => b.ToString().ToUpperInvariant(),
    };

    /// <summary>Botones del mando que el menu no deja asignar a salto / disparo: Select / Start / Middle (moneda e inicio) y Unknown.</summary>
    public static bool BotonReservado(GamepadButton b) => b is GamepadButton.Unknown or GamepadButton.MiddleLeft or GamepadButton.MiddleRight or GamepadButton.Middle;

    static bool Abajo(KeyboardKey k) => k != KeyboardKey.Null && Raylib.IsKeyDown(k);
    static bool Boton(int pad, GamepadButton b) => Raylib.IsGamepadAvailable(pad) && Raylib.IsGamepadButtonDown(pad, b);
    static float Eje(int pad, GamepadAxis a) => Raylib.IsGamepadAvailable(pad) ? Raylib.GetGamepadAxisMovement(pad, a) : 0f;

    /// <summary>Estado de entrada del jugador j (0..3) en esta pasada.</summary>
    public static Entrada Leer(int j)
    {
        var p = J[j];
        var e = new Entrada();
        if (!p.Joystick)
        {
            e.Arr = Abajo(p.Teclas[Up]); e.Aba = Abajo(p.Teclas[Down]); e.Izq = Abajo(p.Teclas[Left]); e.Der = Abajo(p.Teclas[Right]);
            e.B1 = Abajo(p.Teclas[Jump]); e.B2 = Abajo(p.Teclas[Shoot]);
        }
        e.Ini = Raylib.IsKeyDown(KeyboardKey.F1 + j);
        // con controllers.cfg: solo el jugador en JOY lee su mando; KEYBOARD no lee ninguno. Sin cfg: legado (P1 tambien lee el mando 0)
        if (p.Joystick || (!HayCfg && j == 0)) LeerMando(j, p, ref e);
        return e;
    }

    // Mando: direcciones por cruceta / palanca izquierda; salto y disparo por los botones elegidos (los de siempre aceptan ademas su par: salto
    // RightFaceDown + RightFaceLeft, disparo RightFaceRight + RightFaceUp); inicio: Start (MiddleRight).
    static void LeerMando(int j, Jugador p, ref Entrada e)
    {
        int pad = p.Joystick ? PadReal(j) : 0;
        e.Arr |= Boton(pad, GamepadButton.LeftFaceUp) || Eje(pad, GamepadAxis.LeftY) < -0.5f;
        e.Aba |= Boton(pad, GamepadButton.LeftFaceDown) || Eje(pad, GamepadAxis.LeftY) > 0.5f;
        e.Izq |= Boton(pad, GamepadButton.LeftFaceLeft) || Eje(pad, GamepadAxis.LeftX) < -0.5f;
        e.Der |= Boton(pad, GamepadButton.LeftFaceRight) || Eje(pad, GamepadAxis.LeftX) > 0.5f;
        // el par extra solo vale si el otro boton (salto / disparo) no lo tiene asignado: nunca un mismo boton en las dos acciones
        // con controllers.cfg: solo JoyJump / JoyShoot (y solo si el jugador usa joystick); sin cfg: legado (mando 0 en P1 + pares extra)
        if (!HayCfg)
        {
            e.B1 |= (p.JoyJump != GamepadButton.Unknown && Boton(pad, p.JoyJump))
                || (p.JoyJump == GamepadButton.RightFaceDown && p.JoyShoot != GamepadButton.RightFaceLeft && Boton(pad, GamepadButton.RightFaceLeft));
            e.B2 |= (p.JoyShoot != GamepadButton.Unknown && Boton(pad, p.JoyShoot))
                || (p.JoyShoot == GamepadButton.RightFaceRight && p.JoyJump != GamepadButton.RightFaceUp && Boton(pad, GamepadButton.RightFaceUp));
        }
        else if (p.Joystick)
        {
            e.B1 |= p.JoyJump != GamepadButton.Unknown && Boton(pad, p.JoyJump);
            e.B2 |= p.JoyShoot != GamepadButton.Unknown && Boton(pad, p.JoyShoot);
        }
        e.Ini |= Boton(pad, GamepadButton.MiddleRight);
    }
}

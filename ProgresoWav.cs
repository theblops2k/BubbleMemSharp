using System.Diagnostics;
using System.Numerics;
using Raylib_cs;

namespace BubbleMemories.Port;

/// <summary>UNICA interfaz grafica (raylib) de todo lo previo al juego (--ventana): progreso de la extraccion y avisos/errores de ROM.
/// - Progreso (Esperar): UNA barra con porcentaje para la primera ejecucion (Arranque.Preparar): ROM -> Files\. Lista de etapas
///   (Leyendo ROM, Copiando archivos a Files, Verificando archivos), dragoncito y burbujas animados, tiempo transcurrido y restante.
///   Cerrar la ventana (X / ESC) pide confirmacion dentro de la misma interfaz.
/// - Pantallas (Pantalla): titulo, texto y botones (ROM faltante, ROM invalida, reintento). Sin MessageBox.
/// - Aviso (Aviso): franja no bloqueante en la pantalla de progreso (p. ej. no se pudo escribir Files\).
/// Total (00128, sin WAV: el audio nativo renderiza en vivo) = bytes reales de los .bin de Files\ + 1 (version.txt, verificacion).
/// Mientras se lee la ROM la barra es indeterminada. Ventana.Correr la cierra (Cerrar) justo antes de abrir la ventana
/// principal. Si no hay nada que extraer, nunca se abre. Solo ASCII en los textos (fuente por defecto de raylib).</summary>
public static class ProgresoWav
{
    const int W = 600, H = 440;
    static bool _abierta, _xPrev;
    static long _total, _hechas;                         // bytes (copia a Files\) + 1 (version.txt)
    static int _fase, _archivos, _archivosHechos;
    static float _vis;                                   // fraccion mostrada (suavizada hacia hechas / total)
    static volatile string? _aviso;
    static readonly Stopwatch _reloj = new(), _relojAviso = new();
    public static bool Abierta => _abierta;

    public enum Etapa { Leyendo = 0, Copiando = 1, Verificando = 2, Listo = 3 }
    static readonly string[] Nombres = { "Leyendo ROM", "Copiando archivos a Files", "Verificando archivos" };
    public enum Icono { Info, Aviso, Error }

    /// <summary>Etapa actual (la fijan Arranque y Audio; solo cambia la presentacion).</summary>
    public static Etapa Fase { get => (Etapa)Volatile.Read(ref _fase); set => Volatile.Write(ref _fase, (int)value); }

    /// <summary>Suma al total de la barra: bytes a copiar y cantidad de archivos (texto "k de N archivos").</summary>
    public static void Sumar(long bytes, int archivos) { Interlocked.Add(ref _archivos, archivos); Interlocked.Add(ref _total, bytes); }
    /// <summary>Avance en bytes; archivos = archivos completos que representa.</summary>
    public static void Avanzar(long bytes, int archivos = 0) { Interlocked.Add(ref _archivosHechos, archivos); Interlocked.Add(ref _hechas, bytes); }
    /// <summary>Fraccion real (hechas/total); 0 si la barra es indeterminada.</summary>
    public static double Fraccion { get { long t = Interlocked.Read(ref _total); return t > 0 ? Math.Min(1.0, Interlocked.Read(ref _hechas) / (double)t) : 0; } }
    /// <summary>Franja de aviso no bloqueante en la pantalla de progreso (texto sin rutas). null la quita.</summary>
    public static void Aviso(string? texto) => _aviso = texto;
    public static bool HayAviso => _aviso != null;

    /// <summary>Vuelve la barra a cero (reintento tras un error al leer la ROM). La ventana, si esta abierta, sigue abierta.</summary>
    public static void Reiniciar()
    {
        Interlocked.Exchange(ref _total, 0); Interlocked.Exchange(ref _hechas, 0); _archivos = 0; _archivosHechos = 0; _reloj.Reset(); _vis = 0; Fase = Etapa.Leyendo; _aviso = null; _relojAviso.Reset();
    }

    static void Abrir()
    {
        if (_abierta) return;
        Raylib.SetTraceLogLevel(TraceLogLevel.Warning);
        Raylib.InitWindow(W, H, "Bubble Memories");
        Raylib.SetExitKey(KeyboardKey.Null);             // ESC lo manejo yo (cancelar / ultimo boton)
        int mon = Raylib.GetCurrentMonitor();
        Raylib.SetWindowPosition(Math.Max(0, (Raylib.GetMonitorWidth(mon) - W) / 2), Math.Max(0, (Raylib.GetMonitorHeight(mon) - H) / 2));
        Raylib.SetTargetFPS(60);
        _abierta = true; _xPrev = false;
    }

    /// <summary>Cierra la ventana. Si hay un aviso (p. ej. no se pudo escribir Files\) que se vio menos de 3,5 s, lo deja leer
    /// antes de cerrar (Enter / clic / ESC lo saltan). No bloquea el arranque mas que eso.</summary>
    public static void Cerrar()
    {
        if (!_abierta) return;
        if (_aviso != null)
        {
            if (!_relojAviso.IsRunning) _relojAviso.Start();
            while (_relojAviso.ElapsedMilliseconds < 3500 && !Raylib.IsKeyPressed(KeyboardKey.Escape) && !Raylib.IsKeyPressed(KeyboardKey.Enter)
                   && !Raylib.IsMouseButtonPressed(MouseButton.Left))
            {
                Raylib.PollInputEvents();
                Raylib.BeginDrawing();
                Raylib.ClearBackground(Fondo);
                Cabecera("Preparando el juego");
                DibujarProgreso();
                Raylib.EndDrawing();
            }
        }
        CerrarYa();
    }

    static void CerrarYa()
    {
        if (!_abierta) return;
        Raylib.CloseWindow();
        _abierta = false;
    }

    /// <summary>X de la ventana (solo el flanco, por si raylib mantiene el pedido) o ESC.</summary>
    static bool PidioCerrar()
    {
        bool x = Raylib.WindowShouldClose();
        bool borde = x && !_xPrev; _xPrev = x;
        return borde || Raylib.IsKeyPressed(KeyboardKey.Escape);
    }

    // ---------------------------------------------------------------- pantallas con botones
    /// <summary>Pantalla con titulo, texto y botones dentro de la ventana del juego. Devuelve el indice del boton elegido
    /// (X / ESC = ultimo boton). Con mientras != null y sin botones: se muestra hasta que la tarea termine (devuelve -1).</summary>
    public static int Pantalla(string titulo, string cuerpo, string[] botones, Icono icono = Icono.Info, Task? mientras = null)
    {
        Abrir();
        int sel = 0;
        while (true)
        {
            if (mientras != null && mientras.IsCompleted) return -1;
            if (PidioCerrar() && botones.Length > 0) return botones.Length - 1;
            Raylib.BeginDrawing();
            Raylib.ClearBackground(Fondo);
            Cabecera("Preparacion del juego");
            int r = Tarjeta(24, 96, W - 48, H - 96 - 24, titulo, cuerpo, botones, icono, ref sel);
            Raylib.EndDrawing();
            if (r >= 0) return r;
        }
    }

    // ---------------------------------------------------------------- progreso
    /// <summary>Tiempo restante por avance medio: transcurrido / hechas * restantes. Sin datos suficientes: "calculando...".</summary>
    static string Restante(long hechas, long total)
    {
        double t = _reloj.Elapsed.TotalSeconds;
        if (hechas <= 0 || t < 2) return "calculando...";
        double s = t / hechas * Math.Max(0, total - hechas);
        return s < 60 ? $"~{Math.Max(1, (int)Math.Ceiling(s))} s" : $"~{(int)Math.Ceiling(s / 60)} min";
    }

    /// <summary>Abre la ventana (si no lo esta) y dibuja el progreso hasta que termine la tarea. etapa: sin uso (la etapa sale de Fase).
    /// No cierra la ventana (la cierra Cerrar). X / ESC piden confirmacion en pantalla; devuelve false si el usuario confirma la
    /// cancelacion (la ventana ya queda cerrada).</summary>
    public static bool Esperar(Task tarea, string etapa)
    {
        Abrir();
        if (!_reloj.IsRunning) _reloj.Start();
        bool confirmando = false; int sel = 0;
        while (!tarea.IsCompleted)
        {
            if (PidioCerrar()) { confirmando = !confirmando; sel = 0; }
            Raylib.BeginDrawing();
            Raylib.ClearBackground(Fondo);
            Cabecera("Preparando el juego");
            DibujarProgreso();
            int r = -1;
            if (confirmando)
            {
                Raylib.DrawRectangle(0, 0, W, H, new Color(0, 0, 0, 170));
                r = Tarjeta(50, 130, W - 100, 220, "Cancelar la preparacion?",
                            "Si cancelas, el juego se cierra. La proxima vez la preparacion vuelve a empezar.",
                            new[] { "Seguir", "Cancelar y salir" }, Icono.Aviso, ref sel);
            }
            Raylib.EndDrawing();
            if (r == 0) confirmando = false;
            else if (r == 1) { CerrarYa(); return false; }
        }
        // Termino: la barra muestra 100% (no queda en un valor intermedio por el suavizado) un instante antes de seguir.
        if (Fraccion >= 1.0)
        {
            _vis = 1f;
            var fin = Stopwatch.StartNew();
            while (fin.ElapsedMilliseconds < 300) { Raylib.BeginDrawing(); Raylib.ClearBackground(Fondo); Cabecera("Preparando el juego"); DibujarProgreso(); Raylib.EndDrawing(); }
        }
        return true;
    }

    static void DibujarProgreso()
    {
        double t = Raylib.GetTime();
        long total = Interlocked.Read(ref _total), hechas = Interlocked.Read(ref _hechas); int fase = Volatile.Read(ref _fase);
        bool det = total > 0;
        float obj = det ? Math.Min(hechas, total) / (float)total : 0f;
        if (obj < _vis) _vis = obj; else _vis += (obj - _vis) * Math.Min(1f, Raylib.GetFrameTime() * 8f);   // suave hacia adelante
        int pct = det ? (obj >= 1f && _vis > 0.995f ? 100 : Math.Min(99, (int)(_vis * 100))) : 0;
        string puntos = new string('.', (int)(t * 3) % 4);

        // lista de etapas
        for (int i = 0; i < Nombres.Length; i++)
        {
            int y = 106 + i * 32, cx = 40, cy = y + 11;
            if (i < fase)
            {
                Raylib.DrawCircle(cx, cy, 10, Verde);
                Raylib.DrawLineEx(new Vector2(cx - 5, cy), new Vector2(cx - 1, cy + 4), 3, Color.White);
                Raylib.DrawLineEx(new Vector2(cx - 1, cy + 4), new Vector2(cx + 6, cy - 4), 3, Color.White);
                Raylib.DrawText(Nombres[i], 64, y, 20, new Color(150, 210, 150, 255));
            }
            else if (i == fase)
            {
                float p = (float)(Math.Sin(t * 6) + 1) / 2;
                Raylib.DrawCircle(cx, cy, 10, new Color(255, 200, 70, (int)(150 + 105 * p)));
                Raylib.DrawCircle(cx, cy, 4, Color.White);
                Raylib.DrawText(Nombres[i] + puntos, 64, y, 20, Color.White);
            }
            else
            {
                Raylib.DrawCircle(cx, cy, 10, new Color(60, 60, 76, 255));
                Raylib.DrawCircle(cx, cy, 6, Fondo);
                Raylib.DrawText(Nombres[i], 64, y, 20, new Color(110, 110, 130, 255));
            }
        }

        // porcentaje grande a la derecha
        string ps = det ? pct + "%" : "--";
        Raylib.DrawText(ps, W - 24 - Raylib.MeasureText(ps, 60), 112, 60, Color.White);
        string cnt = det ? $"{Volatile.Read(ref _archivosHechos)} de {Volatile.Read(ref _archivos)} archivos ({Math.Min(hechas, total) / 1048576.0:0.0} de {total / 1048576.0:0.0} MB)"
                         : "leyendo la ROM" + puntos;
        Raylib.DrawText(cnt, W - 24 - Raylib.MeasureText(cnt, 20), 178, 20, Color.LightGray);

        // barra
        const int bx = 24, by = 262, bw = W - 48, bh = 28;
        Raylib.DrawRectangle(bx, by, bw, bh, new Color(44, 44, 58, 255));
        if (det)
        {
            int fw = (int)((bw - 4) * _vis);
            if (fw > 0) Raylib.DrawRectangleGradientH(bx + 2, by + 2, fw, bh - 4, new Color(60, 140, 255, 255), new Color(90, 230, 220, 255));
        }
        else
        {
            int tramo = bw / 4;
            double f = (Math.Sin(t * 2.5) + 1) / 2;
            Raylib.DrawRectangleGradientH(bx + 2 + (int)((bw - 4 - tramo) * f), by + 2, tramo, bh - 4, new Color(60, 140, 255, 255), new Color(90, 230, 220, 255));
        }
        Raylib.DrawRectangleLines(bx, by, bw, bh, new Color(120, 120, 140, 255));

        // tiempos
        var el = _reloj.Elapsed;
        Raylib.DrawText($"Tiempo {(int)el.TotalMinutes}:{el.Seconds:00}", bx, by + bh + 14, 20, Color.LightGray);
        string r = "Restante: " + (det ? Restante(hechas, total) : "calculando...");
        Raylib.DrawText(r, bx + bw - Raylib.MeasureText(r, 20), by + bh + 14, 20, Color.LightGray);

        // aviso no bloqueante
        string? av = _aviso;
        if (av != null)
        {
            if (!_relojAviso.IsRunning) _relojAviso.Start();
            const int ay = 350, ah = 60;
            Raylib.DrawRectangleRounded(new Rectangle(bx, ay, bw, ah), 0.15f, 6, new Color(255, 190, 60, 255));
            Raylib.DrawRectangleRounded(new Rectangle(bx + 2, ay + 2, bw - 4, ah - 4), 0.15f, 6, new Color(52, 40, 18, 255));
            Raylib.DrawText("Aviso", bx + 12, ay + 6, 20, new Color(255, 200, 80, 255));
            int ly = ay + 28;
            foreach (var l in Envolver(av, 15, bw - 24)) { Raylib.DrawText(l, bx + 12, ly, 15, Color.White); ly += 20; }
        }
        Raylib.DrawText("ESC: cancelar", W / 2 - Raylib.MeasureText("ESC: cancelar", 15) / 2, H - 22, 15, new Color(110, 110, 130, 255));
    }

    // ---------------------------------------------------------------- dibujo comun
    static readonly Color Fondo = new(24, 24, 32, 255), Verde = new(70, 200, 110, 255), Panel = new(34, 34, 48, 255);
    static readonly Color Azul = new(80, 170, 255, 255);

    // dragoncito 16 x 13 (g verde, w blanco, k negro, r rojo)
    static readonly string[] Dragon =
    {
        "................",
        ".....gggggg.....",
        "...gggggggggg...",
        "..ggwwgggwwggg..",
        "..gwwkgggwwkgg..",
        "..ggwwgggwwggg..",
        "..gggggggggggg..",
        ".ggggwwwwwwgggg.",
        ".gggwwwwwwwwggg.",
        ".gggwwwwwwwwggg.",
        "..ggwwwwwwwwgg..",
        "..gg.wwwwww.gg..",
        "..rrr......rrr..",
    };

    static void Cabecera(string sub)
    {
        double t = Raylib.GetTime();
        // burbujas que suben
        for (int k = 0; k < 6; k++)
        {
            double ph = (t * 0.3 + k / 6.0) % 1.0;
            int bxx = 330 + k * 40 + (int)(Math.Sin(t * 2 + k) * 7), byy = 76 - (int)(ph * 70), rr = 4 + (k % 3) * 3;
            Raylib.DrawCircleLines(bxx, byy, rr, new Color(120, 190, 255, (int)(200 * (1 - ph * 0.6))));
            Raylib.DrawCircle(bxx - rr / 3, byy - rr / 3, 1.5f, new Color(255, 255, 255, 160));
        }
        int oy = 14 + (int)(Math.Sin(t * 5) * 3);
        for (int y = 0; y < Dragon.Length; y++)
            for (int x = 0; x < 16; x++)
            {
                char c = Dragon[y][x];
                if (c == '.') continue;
                Color col = c switch { 'g' => new Color(70, 200, 90, 255), 'w' => new Color(245, 245, 235, 255), 'k' => new Color(20, 20, 20, 255), _ => new Color(230, 70, 60, 255) };
                Raylib.DrawRectangle(24 + x * 4, oy + y * 4, 4, 4, col);
            }
        Raylib.DrawText("Bubble Memories", 108, 12, 30, Color.White);
        Raylib.DrawText(sub, 108, 46, 20, Azul);
        Raylib.DrawLine(0, 80, W, 80, new Color(60, 60, 80, 255));
    }

    static List<string> Envolver(string texto, int tam, int ancho)
    {
        var res = new List<string>();
        foreach (var par in texto.Split('\n'))
        {
            if (par.Length == 0) { res.Add(""); continue; }
            string lin = "";
            foreach (var pal in par.Split(' '))
            {
                string prueba = lin.Length == 0 ? pal : lin + " " + pal;
                if (lin.Length > 0 && Raylib.MeasureText(prueba, tam) > ancho) { res.Add(lin); lin = pal; }
                else lin = prueba;
            }
            res.Add(lin);
        }
        return res;
    }

    /// <summary>Tarjeta con icono, titulo, texto y fila de botones. Devuelve el boton pulsado o -1.</summary>
    static int Tarjeta(int x, int y, int w, int h, string titulo, string cuerpo, string[] botones, Icono ic, ref int sel)
    {
        Color col = ic switch { Icono.Error => new Color(235, 90, 90, 255), Icono.Aviso => new Color(255, 190, 60, 255), _ => Azul };
        Raylib.DrawRectangleRounded(new Rectangle(x, y, w, h), 0.04f, 8, col);
        Raylib.DrawRectangleRounded(new Rectangle(x + 2, y + 2, w - 4, h - 4), 0.04f, 8, Panel);
        int cx = x + 38, cy = y + 38;
        Raylib.DrawCircle(cx, cy, 20, col);
        string sim = ic switch { Icono.Error => "x", Icono.Aviso => "!", _ => "i" };
        Raylib.DrawText(sim, cx - Raylib.MeasureText(sim, 30) / 2, cy - 15, 30, new Color(24, 24, 32, 255));
        Raylib.DrawText(titulo, x + 74, y + 24, 30, Color.White);

        int top = y + 78, bottom = y + h - 62, ancho = w - 48;
        int tam = 20, alto = 26;
        var lineas = Envolver(cuerpo, tam, ancho);
        if (lineas.Count * alto > bottom - top) { tam = 15; alto = 20; lineas = Envolver(cuerpo, tam, ancho); }
        int ly = top;
        foreach (var l in lineas) { Raylib.DrawText(l, x + 24, ly, tam, new Color(215, 215, 225, 255)); ly += l.Length == 0 ? alto / 3 : alto; }
        return FilaBotones(botones, ref sel, x + w - 24, y + h - 56);
    }

    static int FilaBotones(string[] b, ref int sel, int xDer, int y)
    {
        int n = b.Length;
        if (n == 0) return -1;
        const int bh = 40, sep = 12;
        var anchos = b.Select(s => Raylib.MeasureText(s, 20) + 40).ToArray();
        int x = xDer - anchos.Sum() - sep * (n - 1);
        if (Raylib.IsKeyPressed(KeyboardKey.Left)) sel = (sel + n - 1) % n;
        if (Raylib.IsKeyPressed(KeyboardKey.Right) || Raylib.IsKeyPressed(KeyboardKey.Tab)) sel = (sel + 1) % n;
        var m = Raylib.GetMousePosition();
        bool movio = Raylib.GetMouseDelta() != Vector2.Zero;
        int res = -1;
        for (int i = 0; i < n; i++)
        {
            var r = new Rectangle(x, y, anchos[i], bh);
            bool sobre = Raylib.CheckCollisionPointRec(m, r);
            if (sobre && movio) sel = i;
            bool foco = i == sel;
            if (foco) Raylib.DrawRectangleRounded(new Rectangle(x - 2, y - 2, anchos[i] + 4, bh + 4), 0.3f, 8, Color.White);
            Color fondo = i == 0 ? (foco ? new Color(70, 150, 255, 255) : new Color(50, 120, 220, 255)) : (foco ? new Color(90, 90, 112, 255) : new Color(62, 62, 80, 255));
            Raylib.DrawRectangleRounded(r, 0.3f, 8, fondo);
            Raylib.DrawText(b[i], x + (anchos[i] - Raylib.MeasureText(b[i], 20)) / 2, y + 10, 20, Color.White);
            if (sobre && Raylib.IsMouseButtonPressed(MouseButton.Left)) res = i;
            x += anchos[i] + sep;
        }
        if (Raylib.IsKeyPressed(KeyboardKey.Enter) || Raylib.IsKeyPressed(KeyboardKey.KpEnter) || Raylib.IsKeyPressed(KeyboardKey.Space)) res = sel;
        return res;
    }
}

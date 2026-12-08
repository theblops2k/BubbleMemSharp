namespace BubbleMemories.Port;

/// <summary>
/// Pools de tareas de objeto (0xC5A20..0xC5BC3). Cabecera delante del pool: L(-0x10) guion, L(-0x0C) frames corridos, W(-8) cantidad de
/// ranuras, L(-6) clase (nibble alto del primer byte); tamano de ranura = W(0xC5BC4 + 2 * clase) de la ROM. Ranura: bit 7 de B(+0) en
/// uso, W(+2) espera (corre cuando baja de 0), L(+4) rutina del proximo paso, L(+8) base del pool.
/// En el original cada paso es una rutina que deja W(+2) y L(+4) y vuelve. Aca una tarea es un iterador que entrega (espera, paso):
/// el port escribe esos dos campos igual que el original. Lo que NO se iguala: los registros guardados dentro de la ranura
/// (+0x0C / +0x1C / +0x4C segun la clase).
/// </summary>
public sealed class Pools
{
    readonly Mem m;
    readonly Dictionary<uint, Func<uint, IEnumerator<(int espera, uint paso)>>> rutinas = new();
    readonly Dictionary<uint, (IEnumerator<(int espera, uint paso)> co, uint paso)> vivas = new();   // por direccion de ranura

    public Pools(Mem mem) { m = mem; }

    public void Reset() => vivas.Clear();

    /// <summary>Asocia la direccion de entrada de una tarea de pool con su traduccion (recibe la direccion de su ranura, a6).</summary>
    public void Registrar(uint direccion, Func<uint, IEnumerator<(int, uint)>> tarea) => rutinas[direccion] = tarea;

    uint Paso(uint pool) => m.W(0xC5BC4 + 2u * (uint)(m.B(pool - 6) >> 4));

    /// <summary>0xC5A20: argumentos en orden de pila (clase, ranuras, guion, pool).</summary>
    public void Init(uint clase, ushort ranuras, uint guion, uint pool)
    {
        m.L(pool - 0x0C, 0); m.W(pool - 8, ranuras); m.L(pool - 0x10, guion); m.L(pool - 6, clase);
        uint n = ranuras * Paso(pool);
        for (uint a = pool; a < pool + n; a++) m.B(a, 0);
    }

    /// <summary>0xC5AD8: primera ranura libre; devuelve su direccion o 0.</summary>
    public uint Spawn(uint rutina, uint pool)
    {
        uint paso = Paso(pool), s = pool;
        for (int n = m.W(pool - 8); n > 0; n--, s += paso)
        {
            bool usada = (m.B(s) & 0x80) != 0;
            m.B(s, (byte)(m.B(s) | 0x80));                  // tas
            if (!usada) { m.L(s + 4, rutina); m.L(s + 8, pool); vivas.Remove(s); return s; }
        }
        return 0;
    }

    /// <summary>0xC5A5E: un frame del pool: guion (0xC5A7A), pasada (0xC5B18) y contador.</summary>
    public void Run(uint pool) { foreach (int _ in RunCo(pool)) throw new NotImplementedException("A010 dentro de una tarea de pool sin corredor reanudable"); }

    /// <summary>Marca de paso para una tarea que hace A010 (espera de la tarea del planificador que corre el pool) en medio de su paso:
    /// el corredor cede esos frames y despues sigue con la misma tarea, sin tocar W(+2) ni L(+4).</summary>
    public const uint EsperaDelCorredor = 0xFFFFFFFF;

    /// <summary>Como Run, pero reanudable: entrega los frames que pide una tarea con EsperaDelCorredor.</summary>
    public IEnumerable<int> RunCo(uint pool)
    {
        uint g = m.L(pool - 0x10);
        if (g != 0)
            for (; m.L(g) != 0xFFFFFFFF; g += 8)
                if (m.L(g) == m.L(pool - 0x0C)) Spawn(m.L(g + 4), pool);
        uint paso = Paso(pool), s = pool;
        for (int n = m.W(pool - 8); n > 0; n--, s += paso)
        {
            if ((m.B(s) & 0x80) == 0) { vivas.Remove(s); continue; }
            ushort w = (ushort)(m.W(s + 2) - 1); m.W(s + 2, w);
            if ((short)w >= 0) continue;
            if (!vivas.TryGetValue(s, out var v) || v.paso != m.L(s + 4))      // tarea nueva (o cambiada desde afuera): arranca por su entrada
            {
                if (!rutinas.TryGetValue(m.L(s + 4), out var crear)) throw new NotImplementedException($"tarea de pool 0x{m.L(s + 4):X} sin traducir");
                v = (crear(s), m.L(s + 4));
            }
            bool sigue = v.co.MoveNext();
            while (sigue && v.co.Current.paso == EsperaDelCorredor) { yield return v.co.Current.espera; sigue = v.co.MoveNext(); }
            if (sigue)
            {
                m.W(s + 2, (ushort)v.co.Current.espera); m.L(s + 4, v.co.Current.paso);
                vivas[s] = (v.co, v.co.Current.paso);
            }
            else { m.B(s, (byte)(m.B(s) & ~0x80)); vivas.Remove(s); }           // la tarea termino: bclr #7,(A6)
        }
        m.L(pool - 0x0C, m.L(pool - 0x0C) + 1);
    }
}

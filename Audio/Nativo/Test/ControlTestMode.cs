namespace SoundNative.Test;

/// <summary>00071 paso 6: logica del test mode sin ventana (testeable): seleccion circular de los ids del catalogo,
/// PLAY/STOP y sesion limpia al cambiar de id mientras suena. La UI Raylib (SoundTest) solo dibuja y llama a estos metodos.</summary>
public sealed class ControlTestMode
{
    readonly Func<int, SesionTest> crear;
    public SesionTest Sesion { get; private set; }
    /// <summary>Cantidad de sesiones creadas (diagnostico: 1 inicial + 1 por cada cambio de id durante PLAY).</summary>
    public int SesionesCreadas { get; private set; }
    /// <summary>Se invoca al reemplazar la sesion (la UI reconecta el audio).</summary>
    public event Action<SesionTest>? SesionNueva;

    public ControlTestMode(Func<int, SesionTest> crear, int indice = 0)
    {
        this.crear = crear;
        Sesion = Nueva(indice);
    }

    SesionTest Nueva(int indice)
    {
        var s = crear(indice); SesionesCreadas++;
        s.Ir(indice);
        SesionNueva?.Invoke(s);
        return s;
    }

    public int Indice => Sesion.Indice;
    public int Cantidad => Sesion.Sonidos.Count;
    public Sonido Actual => Sesion.Actual;
    public bool Sonando => Sesion.Sonando != null;

    public void Siguiente() => Seleccionar((Indice + 1) % Cantidad);
    public void Anterior() => Seleccionar((Indice + Cantidad - 1) % Cantidad);

    /// <summary>Cambia de id; si hay un sonido en curso crea una sesion limpia (sin estado residual del anterior).</summary>
    public void Seleccionar(int i)
    {
        if (Sonando) Sesion = Nueva(i); else Sesion.Ir(i);
    }

    public void Play() => Sesion.Play();
    public void Stop() => Sesion.Stop();
}

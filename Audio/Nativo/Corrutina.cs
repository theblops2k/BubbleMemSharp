namespace SoundNative;

/// <summary>00050 (E7k): corrutina determinista sobre un hilo de fondo con traspaso estricto (handshake).
/// En todo momento corre a lo sumo uno de los dos lados: el llamador de <see cref="Reanudar"/> queda bloqueado
/// mientras el cuerpo corre, y el cuerpo queda bloqueado en <see cref="Ceder"/> mientras corre el llamador.
/// Excepciones del cuerpo se relanzan en el llamador de Reanudar. Reanudar tras el fin = no-op.
/// <see cref="Dispose"/> descarta una corrutina suspendida sin dejar el hilo colgado.</summary>
public sealed class Corrutina : IDisposable
{
    sealed class Descartada : Exception { }

    readonly SemaphoreSlim alCuerpo = new(0, 1), alLlamador = new(0, 1);
    Action? cuerpo;
    Thread? hilo;
    Exception? error;
    bool descartar, dentro;

    /// <summary>true cuando el cuerpo termino (normal, por excepcion o descartado).</summary>
    public bool Terminada { get; private set; }
    /// <summary>true si la corrutina fue iniciada y aun no termino.</summary>
    public bool Activa => hilo != null && !Terminada;
    /// <summary>true si el hilo actual es el del cuerpo (Ceder solo es valido ahi).</summary>
    public bool EnCuerpo => hilo != null && Thread.CurrentThread == hilo;

    /// <summary>Prepara el cuerpo; no lo ejecuta hasta el primer Reanudar.</summary>
    public void Iniciar(Action c)
    {
        if (Activa) throw new InvalidOperationException("corrutina activa");
        cuerpo = c; error = null; descartar = false; Terminada = false;
        hilo = new Thread(Correr) { IsBackground = true, Name = "Corrutina" };
        hilo.Start();
    }

    void Correr()
    {
        alCuerpo.Wait();
        try { if (!descartar) cuerpo!(); }
        catch (Descartada) { }
        catch (Exception e) { error = e; }
        Terminada = true;
        alLlamador.Release();
    }

    /// <summary>Corre el cuerpo hasta la siguiente cesion o el fin. Devuelve true si termino.</summary>
    public bool Reanudar()
    {
        if (hilo == null || Terminada) return true;
        if (EnCuerpo || dentro) throw new InvalidOperationException("Reanudar reentrante");
        dentro = true;
        alCuerpo.Release();
        alLlamador.Wait();
        dentro = false;
        if (Terminada)
        {
            hilo.Join();
            var e = error; error = null;
            if (e != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
        }
        return Terminada;
    }

    /// <summary>Llamada desde el cuerpo: devuelve el control al llamador de Reanudar y espera la proxima reanudacion.</summary>
    public void Ceder()
    {
        if (!EnCuerpo) throw new InvalidOperationException("Ceder fuera del cuerpo");
        alLlamador.Release();
        alCuerpo.Wait();
        if (descartar) throw new Descartada();
    }

    /// <summary>Descarta la corrutina: si esta suspendida, la desbloquea para que termine sin seguir el cuerpo.</summary>
    public void Dispose()
    {
        if (hilo != null && !Terminada && !EnCuerpo)
        {
            descartar = true;
            alCuerpo.Release();
            alLlamador.Wait();
            hilo.Join();
        }
        error = null;
    }
}

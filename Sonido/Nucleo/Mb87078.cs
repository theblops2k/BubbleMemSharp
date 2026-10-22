// MB87078 (control de volumen de 4 canales) y mezcla final de la placa Taito EN (fase 4 del audio).
// Escrituras del programa (C110C2-C110E2, cada tick de 1 kHz): byte en 340000 = control (canal 7,6,5,4 -> bits 0-1 canal,
// bit 2 EN), byte en 340002 = dato de 6 bits del canal elegido. El dato sale de la DPRAM 140FF0/FF2/FF4/FF6 (CPU principal
// C007F8..C007FB = B(0x4001AE) & 0x3F): canal 3 <- C007FB, 2 <- C007FA, 1 <- C007F9, 0 <- C007F8. En MAME (log corto) siempre 0x30.
// Medido en MAME 0.289 (WAV con C007F8..FB forzados, 5-10 s, RMS):
//   - solo el canal 2 cambia la salida izquierda y el canal 3 la derecha; los canales 0 y 1 no cambian nada.
//   - 1 dB por paso (0x3F -> 0x30: x5,69; 0x30 -> 0x20: x0,16): el doble de los 0,5 dB del chip -> se aplica 2 veces.
//   - con 0x30 (-15 dB) la salida de MAME es 0,1538 de la del ES5505 propio -> constante K = 0,1538 / 10^(-15/20) = 0,865.
// Bits C0 / C32 del control (bits 3-4): el programa nunca los pone; se guardan sin efecto (valor neutro).
namespace Sonido.Nucleo;

public sealed class Mb87078
{
    public readonly byte[] Dato = { 0x3F, 0x3F, 0x3F, 0x3F };   // reset: 0 dB (neutro)
    public readonly byte[] Control = { 0x04, 0x05, 0x06, 0x07 }; // reset: EN en todos (neutro)
    public int Canal;

    /// <summary>Escritura de un byte en 340000-340003 (MAME: umask 0xFF00 -> solo bytes pares).</summary>
    public void Escribir(uint a, byte v)
    {
        if ((a & 1) != 0) return;
        if ((a & 2) == 0) { Canal = v & 3; Control[Canal] = (byte)(v & 0x1F); }
        else Dato[Canal] = (byte)(v & 0x3F);
    }

    /// <summary>Ganancia lineal del canal tal como la aplica MAME (1 dB por paso; EN = 0 -> silencio).</summary>
    public double Ganancia(int c)
    {
        if ((Control[c] & 0x04) == 0) return 0;
        int pasos = Dato[c] ^ 0x3F;
        return Math.Pow(10, -pasos / 20.0);
    }
}

/// <summary>Salida de la placa: ES5505 -> ES5510 (paso directo, ver Es5510Host) -> MB87078 canales 2 (izq) / 3 (der).</summary>
public sealed class MezclaTaitoEn
{
    public const double K = 0.865;                     // constante medida contra MAME (ver arriba); origen sin identificar
    readonly Mb87078 _mb;
    public MezclaTaitoEn(Mb87078 mb) { _mb = mb; }
    bool _hay;
    byte _d2, _c2, _d3, _c3;
    double _gl, _gr;

    public (short izq, short der) Mezclar(int l, int r)
    {
        // Ganancias en cache: se recalculan (mismo calculo) solo si cambia el dato o el control de los canales 2 / 3.
        if (!_hay || _mb.Dato[2] != _d2 || _mb.Control[2] != _c2 || _mb.Dato[3] != _d3 || _mb.Control[3] != _c3)
        {
            _d2 = _mb.Dato[2]; _c2 = _mb.Control[2]; _d3 = _mb.Dato[3]; _c3 = _mb.Control[3]; _hay = true;
            _gl = K * _mb.Ganancia(2); _gr = K * _mb.Ganancia(3);
        }
        double gl = _gl, gr = _gr;
        return ((short)Math.Clamp((int)Math.Round(l * gl), -32768, 32767), (short)Math.Clamp((int)Math.Round(r * gr), -32768, 32767));
    }
}

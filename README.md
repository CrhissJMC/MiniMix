# Mini-Mixer

> **Descargar:** [Releases](https://github.com/CrhissJMC/MiniMix/releases): instalador `MiniMixer-Setup-x.y.z.exe` o portable `MiniMixer.exe`.
> **Instalar desde cero (paso a paso):** [INSTALAR.md](INSTALAR.md)

Mezclador de audio ligero para Windows (WPF + NAudio), inspirado en Voicemeeter Potato pero reducido a lo que hace falta en el día a día:
**mezclador por aplicación** y 3 salidas físicas (A1–A3):

- **MixSalidas**: un dispositivo de reproducción virtual que se pone como salida predeterminada de Windows. Cada app que suena en él se captura por separado y va a A1/A2/A3 según sus botones, así puede sonar en varios dispositivos a la vez. Hace falta un altavoz virtual; ya no se usa Voicemeeter: `tools/mixsalidas.ps1` activa el de AudioRelay (firmado por Microsoft) y lo llama "MixSalidas". Medido con un tono de 1 kHz: misma captura y misma curva de volumen que con el de Voicemeeter.
- **Volumen de Windows ↔ fader de MixSalidas**: enlazados en ambos sentidos. Ese volumen no se aplica a lo capturado (medido: igual al 100 % que al 25 %), así que el mixer lo aplica a las apps capturadas. El volumen y el mute por app de Windows sí afectan a la captura (medido), por eso los faders de las apps funcionan también para lo ruteado.
- **A1–A3**: salidas físicas, cada una en su dispositivo. Por defecto su 100 % equivale a 0 dB (el audio sale tal cual); el tope se ajusta en Configuración.

Todos los faders van en % con curva de audio (50 % ≈ −12 dB respecto al 100 %). La salida lleva un limitador suave en lugar de recorte duro. La interfaz se adapta al ancho de la ventana (2 disposiciones), y las apps se muestran minimizadas como teclas de un Stream Deck (icono, nombre, %, altavoz para silenciar y medidor) o desplegadas en una franja con degradado, como la pantalla del Stream Deck +. En la pestaña **Celular** se enciende el control remoto (ver más abajo). En la pestaña **Temas** se cambian colores, transparencia (Windows 11 22H2 o posterior), bloom, esquinas y el relleno de los huecos del panel. Un clic fuera de los controles pasa de una vista a otra, y la rueda del ratón cambia el volumen (2 % por paso).

Requisitos: Windows 10 2004 (build 19041) o posterior, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), x64.

```bash
powershell -ExecutionPolicy Bypass -File tools\install.ps1
```

El script compila en Release, instala en `%LOCALAPPDATA%\Programs\MiniMixer` (sin administrador) y crea el acceso directo "Mini-Mixer" en el menú Inicio. Si la app está abierta, la cierra antes y la vuelve a abrir. Hay que volver a ejecutarlo después de cada cambio en el código.

Pestaña **Configuración** (se guarda en `%APPDATA%\MiniMixer\settings.json`, junto con los dispositivos elegidos en cada fila y las secciones ocultas):
- **Nivel máximo de las salidas**: el nivel que entrega A1/A2/A3 con el fader al 100 %, de −40 a +6 dB, con 0 dB (estándar) en el centro de la barra. Es un segundo control interno: el fader nunca lo supera.
- **Frecuencia de mezcla**: 44.1 / 48 / 96 / 192 kHz; se aplica al reiniciar. Medido con apps sonando: a 48 kHz ≈ 0.6 % de un núcleo en la bandeja y a 192 kHz ≈ 9 %. Las fuentes (apps, Discord) trabajan a 48 kHz, así que 192 kHz no añade calidad audible.
- **Iniciar con Windows**.

**Memoria por aplicación**: se guarda el volumen, el mute y el ruteo (A1/A2/A3) de cada app, identificada por su ejecutable (`brave`, `discord`…), en `settings.json › Apps`. Cuando la app vuelve a abrirse se le aplican solos, y si abre sesiones de audio nuevas se igualan a lo que muestra su fila. Los cambios hechos desde el mezclador de volumen de Windows también se recuerdan.

La sección "HARDWARE OUT · A1 A2 A3" reúne todo lo de cada salida: dispositivo, volumen, mute y procesado (EQ de 3 bandas, HPF/LPF, paneo y brillo).

No hay tira de micrófono, micrófono virtual ni entradas virtuales (se quitaron en la 1.1.0): en Discord/Meet se elige directamente el micrófono real. El gate, el denoiser y el compresor siguen en el motor (`ChannelProcessor`), desactivados y sin controles en la interfaz.

Rendimiento: `MMDevice.FriendlyName` tarda 35–65 ms por dispositivo, porque el driver recorre todas las propiedades. Por eso los nombres se leen una sola vez (`DeviceCatalog.NameOf`); antes, el sondeo de apps costaba ~33 % de un núcleo.

Funcionamiento en segundo plano:
- La **X** solo oculta la ventana; el audio sigue funcionando y Mini-Mixer queda en la bandeja del sistema. Para cerrarla del todo: clic derecho en el icono › **Salir**.
- Solo puede haber una instancia: abrirla otra vez muestra la que ya está en marcha.
- **Inicio con Windows** (activado en el primer arranque): `HKCU\...\Run` → `MiniMixer.exe --tray`, que arranca sin mostrar la ventana. Se activa o desactiva desde el menú del icono.
- `MiniMixer.exe --exit` cierra limpiamente la instancia en marcha.
- Con la ventana oculta se pausan los medidores, para consumir lo mínimo.

## Control desde el celular

En **Celular** › «Permitir el control desde el celular» Mini-Mixer atiende en la red local (puerto 8765 o el siguiente libre), con un WebSocket por celular: los cambios viajan en ambos sentidos. Hay dos formas de entrar:

- **App para Android** (`android/`, Kotlin + Compose): el mismo mezclador que en el PC y con su mismo tema. Se instala con un QR (el APK va dentro de Mini-Mixer) y se empareja una sola vez; después encuentra el PC sola por UDP, aunque cambie de dirección.
- **Navegador**: página web con un QR que lleva la dirección y un token al azar de 128 bits.

Seguridad:

- Apagado de fábrica; sólo atiende direcciones privadas.
- Emparejar la app: intercambio ECDH P-256 y un código de 6 cifras que debe coincidir en las dos pantallas; hay que aceptarlo en el PC. Cada celular tiene su propia clave, que se puede quitar por separado, y también comprueba la identidad del PC.
- El token no viaja por la red: el servidor manda un número al azar y el celular responde HMAC-SHA256. Sin autenticarse no se recibe ni se puede enviar nada.
- «Generar código nuevo» desconecta a los navegadores y anula los QR anteriores.
- Usa HTTP sin cifrar: quien pueda espiar la red podría ver los volúmenes y los nombres de las apps, y quien pueda alterar el tráfico podría suplantar la página. Está pensado para la red de casa, no para redes públicas.

## Estructura

```
android/                         app para el celular (se compila con tools/build-android.ps1)
MiniMixer.sln
src/MiniMixer/
├─ MiniMixer.csproj              net8.0-windows, WPF, NAudio 2.2.1, x64
├─ App.xaml(.cs)                 arranque y tema
├─ MainWindow.xaml(.cs)          UI: Hardware Out | MixSalidas, Aplicaciones
├─ Remote/                      control desde el celular: servidor, emparejamiento, búsqueda, QR y página web
├─ Theming/                     tema: ajustes, paleta calculada y aplicación en caliente
├─ Themes/Dark.xaml              estilos (los colores los pone Theming/ según el tema)
├─ Controls/
│  ├─ VuMeter.cs                 medidor estéreo dibujado con OnRender (-60..0 dBFS)
│  ├─ Knob.cs                    perilla (arrastre vertical, rueda, doble clic = reset)
│  ├─ PanPad.cs                  pad XY "Intellipan"
│  └─ FaderBehavior.cs           doble clic / rueda en los faders
├─ Audio/
│  ├─ AudioEngine.cs             motor: lista de canales + buses
│  ├─ InputChannel.cs            fuente → conversión → remuestreo → DSP → buses
│  ├─ OutputBus.cs               bus A1..An: FIFO por canal + mezcla en el hilo de WasapiOut
│  ├─ ChannelProcessor.cs        Gate → Denoiser → EQ → Compresor → Ganancia/Paneo → Medidor
│  ├─ LevelMeter.cs              pico + RMS
│  ├─ SampleConversion.cs        PCM16/24/32/float → float, adaptador a estéreo
│  ├─ DeviceCatalog.cs           enumeración de endpoints WASAPI
│  ├─ Dsp/Biquad.cs              filtros RBJ (shelf, peaking, HPF, LPF)
│  ├─ Dsp/Equalizer.cs           EQ 3 bandas + HPF/LPF
│  ├─ Sources/                   IAudioSource, captura por proceso
│  └─ Interop/                   COM: ActivateAudioInterfaceAsync, IAudioClient, IAudioCaptureClient
├─ Sessions/AudioSessionService.cs   Audio Session Manager de Windows (apps con audio)
└─ ViewModels/                   MVVM sin dependencias externas
```

## Arquitectura del audio

Formato interno fijo: **48 kHz · estéreo · float32**.

```
App X (Process Loopback) ────► InputChannel ─► ChannelProcessor (DSP, una vez) ─┬─► FIFO ─► OutputBus A1 ─► WasapiOut (altavoces)
                                                                                ├─► FIFO ─► OutputBus A2 ─► WasapiOut (auriculares)
                                                                                └─► FIFO ─► OutputBus A3 ─► WasapiOut (...)
```

- **Push en la captura, pull en la salida.** Cada fuente entrega bloques en su propio hilo. El canal convierte, remuestrea (WDL) si hace falta y aplica el DSP **una sola vez**; luego copia el resultado a la FIFO de cada bus al que está ruteado.
- **Cada bus lleva su propio reloj.** El hilo de `WasapiOut` de cada bus suma las FIFOs, aplica fader/mute y mide. Así un canal puede sonar a la vez en varios dispositivos.
- **Deriva de reloj.** Dos tarjetas nunca van exactamente a 48 000 Hz. Aquí se resuelve de forma simple: 20 ms de pre-buffer y, si una FIFO pasa de 150 ms, se vacía (un clic breve cada mucho tiempo). La mejora natural es un remuestreo adaptativo (ajustar la relación ±0.1 % según el nivel de la FIFO).
- **Sin asignaciones en el hilo de audio**: los buffers se reutilizan y los parámetros que escribe la UI se leen una vez por bloque. Los coeficientes del EQ se recalculan en el hilo de audio cuando cambian.

### DSP por canal

| Etapa | Implementación |
|---|---|
| Gate | Envolvente pico (ataque instantáneo, release 50 ms). Knob 0–10 → umbral −75…−30 dBFS. Apertura 1 ms, cierre 80 ms |
| Denoiser | Expansor descendente 1:3 (umbral −70…−35 dBFS). Es un "denoiser" ligero: para supresión real de ruido conviene integrar **RNNoise** (P/Invoke a `rnnoise.dll`, tramas de 480 muestras a 48 kHz) |
| EQ | Low shelf 120 Hz, peaking 1 kHz (Q 0.8), high shelf 8 kHz, ±12 dB; HPF 20–500 Hz y LPF 2–20 kHz de 12 dB/oct |
| Compresor | Knob 0–10 → umbral 0…−30 dB, ratio 1…4, make-up automático |
| Intellipan | X = paneo (ley de balance), Y = brillo (±6 dB en el shelf de agudos) |
| Fader | −60…+12 dB con rampa por bloque (sin "zipper noise") |

## Audio Session Manager: detectar y controlar otras aplicaciones

Windows asigna a cada app que reproduce audio una **sesión de audio** por dispositivo de salida. Es lo que muestra el "Mezclador de volumen". La API es `IAudioSessionManager2`, que NAudio envuelve:

```csharp
var enumerator = new MMDeviceEnumerator();
foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
{
    var manager = device.AudioSessionManager;   // IAudioSessionManager2 de ese endpoint
    manager.RefreshSessions();                  // vuelve a pedir el IAudioSessionEnumerator
    var sessions = manager.Sessions;

    for (int i = 0; i < sessions.Count; i++)
    {
        AudioSessionControl s = sessions[i];
        if (s.State == AudioSessionState.AudioSessionStateExpired) continue;

        uint pid  = s.GetProcessID;                     // IAudioSessionControl2
        float vol = s.SimpleAudioVolume.Volume;         // ISimpleAudioVolume, 0..1
        bool mute = s.SimpleAudioVolume.Mute;
        float pk  = s.AudioMeterInformation.MasterPeakValue; // medidor gratis, lo calcula Windows

        s.SimpleAudioVolume.Volume = 0.5f;              // cambiar volumen de ESA app
        s.SimpleAudioVolume.Mute = true;                // silenciarla
    }
}
```

Puntos clave (todos implementados en `AudioSessionService` y `AppStripViewModel`):

1. **Hay un gestor por dispositivo.** Una app que suena en altavoces y auriculares tiene dos sesiones. Por eso se **agrupan por PID** y el fader escribe en todas.
2. **Nombre de la app.** `DisplayName` suele venir vacío o como recurso (`@%SystemRoot%\...`). Se usa como alternativa `Process.MainModule.FileVersionInfo.FileDescription` y, si el proceso está elevado y no deja leerlo, `ProcessName`.
3. **Sesiones de sistema.** `IsSystemSoundsSession` identifica "Sonidos del sistema" (PID 0). Se puede cambiar su volumen, pero no capturarla por proceso.
4. **Excluir nuestro propio PID.** Si no, los `WasapiOut` del mezclador aparecerían como una app más y rutearlos crearía realimentación.
5. **Detección de altas y bajas.** Aquí se hace **sondeo cada 1 s** (simple y barato). La alternativa por eventos es `AudioSessionManager.OnSessionCreated` para las nuevas sesiones y `AudioSessionControl.RegisterEventClient(IAudioSessionEventsHandler)` para `OnStateChanged`/`OnSessionDisconnected`/`OnVolumeChanged`. Esas notificaciones llegan en hilos COM del sistema y hay que pasarlas al Dispatcher; aun así conviene mantener un barrido periódico, porque las sesiones expiradas no siempre avisan.
6. **Sincronización con Windows.** Si el usuario cambia el volumen desde el mezclador de Windows, el sondeo actualiza el fader sin volver a escribirlo (bandera `_syncing`).

### Ruteo por aplicación (A1/A2/A3)

Cambiar el volumen de una app es fácil. **Enviarla a varias salidas** no lo es, porque Windows sólo deja elegir un dispositivo por app. Mini-Mixer usa la API **Application Loopback** (Windows 10 2004+):

- `ActivateAudioInterfaceAsync("VAD\\Process_Loopback", IID_IAudioClient, PROPVARIANT{VT_BLOB → AUDIOCLIENT_ACTIVATION_PARAMS{PROCESS_LOOPBACK, pid, INCLUDE_TARGET_PROCESS_TREE}})` devuelve un `IAudioClient` que captura **sólo el audio de ese proceso y sus hijos** (necesario para Chrome/Edge/Discord, que reproducen desde un subproceso).
- No admite `GetMixFormat`, así que se pide un formato fijo (48 kHz/16 bits/estéreo con `AUTOCONVERTPCM`).
- La activación, `Initialize`, y el bucle `GetBuffer`/`ReleaseBuffer` corren en un hilo MTA propio (`ProcessLoopbackCapture`).

Al activar A1..A3 en una app se crea un `InputChannel` con esa fuente; al desactivarlos todos, se destruye.

**Importante: audio duplicado.** La captura no "roba" el audio: la app sigue sonando en su dispositivo original. Para que sólo suene a través del mezclador, en *Configuración → Sistema → Sonido → Mezclador de volumen* asigna a esa app una salida que no escuches (p. ej. MixSalidas). La captura por proceso es independiente del endpoint, así que Mini-Mixer la seguirá recibiendo. Esto se puede automatizar con la interfaz no documentada `IAudioPolicyConfigFactory::SetPersistedDefaultAudioEndpoint` (la que usan EarTrumpet y SoundSwitch). Su GUID cambia según la build de Windows, por eso queda fuera de esta base.

> Pendiente de comprobar en tu máquina: si silenciar la sesión de la app en Windows también silencia lo capturado por loopback de proceso. Con el enfoque de "salida muda" descrito arriba no hace falta silenciarla.

## Limitaciones conocidas / siguientes pasos

- Persistencia de la configuración (JSON en `%AppData%`), que hoy no existe.
- Reacción a conectar o desconectar dispositivos (`IMMNotificationClient` vía `MMDeviceEnumerator.RegisterEndpointNotificationCallback`).
- Remuestreo adaptativo contra la deriva de reloj en lugar de vaciar la FIFO.
- RNNoise para el denoiser.
- Iconos de las apps (`SHGetFileInfo` / `Icon.ExtractAssociatedIcon` sobre la ruta del proceso).

## Calidad de audio (medida)

`tools` no incluye el banco de pruebas, pero el método es este: un tono de 997 Hz en un dispositivo virtual, capturado por proceso, mezclado por el motor y grabado de nuevo por loopback; luego se mide THD+N y se buscan clics.

| Versión | Bus a −20 dB | Bus a 0 dB | Clics |
|---|---|---|---|
| 1.0.0 | THD+N −27 dB | −5.6 dB (saturación) | cientos por segundo a 0 dB o a 192 kHz |
| 1.0.1 | −56 dB | −56 dB | ninguno, a 48 / 96 / 192 kHz |

−56 dB es el límite de la propia cadena de medición: el tono directo, sin Mini-Mixer, da lo mismo.

Errores corregidos en 1.0.1:
- `OutputBus.Mix` limpiaba el buffer con `Array.Clear`, pero WasapiOut pasa un `float[]` que en realidad es un `byte[]` (NAudio `WaveBuffer`), así que solo se borraba 1/4. El resto de la mezcla anterior se volvía a sumar: una realimentación que con el bus cerca de 0 dB se desbocaba. Ese era el "ruido por encima de −20 dB".
- El remuestreo de entrada (WDL) vaciaba la FIFO y rellenaba con ceros en cada bloque: ahora mantiene 10 ms de reserva.
- El remuestreo de salida lo hace el bus (WDL continuo) a la frecuencia del dispositivo, en vez del DMO de NAudio, que metía un clic por bloque.
- La captura por proceso pasa de PCM de 16 bits a float de 32 bits.

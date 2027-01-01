[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · **Español** · [Français](README.fr.md) · [Português (BR)](README.pt-BR.md) · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

# VoxLane

Usa tu móvil Android como micrófono de Windows y escucha el audio del PC en los auriculares conectados al móvil. Puedes hablar y escuchar al mismo tiempo a través de tu red local. Todas las funciones son gratuitas, sin cuenta ni suscripción.

Las aplicaciones de Windows y Android y el sitio web usan el idioma del sistema. También puedes elegir entre español, inglés, ruso, ucraniano, alemán, francés, portugués de Brasil, japonés, coreano y chino simplificado.

[Sitio web](https://coverushka.github.io/VoxLane/?lang=es) · [Última versión](https://github.com/CovERUshKA/VoxLane/releases/latest) · [API pública](../../SDK/README.md) · [Guía de compilación](../Build.md)

<img src="../../docs/assets/screens/es/windows.png" width="72%" alt="Controles de voz y envío de audio estéreo al móvil en VoxLane para Windows"> <img src="../../docs/assets/screens/es/android.png" width="23%" alt="Conexión y selección del micrófono en VoxLane para Android">

**Apariencia.** Elige el tema en la parte superior de la aplicación o del sitio. El monitor sigue al sistema, el sol activa el tema claro y la luna, el oscuro. Cada aplicación y el navegador guardan su propia elección. En Android, toca el icono del tema en la cabecera o busca la opción junto a las actualizaciones.

## Descargas

| Dispositivo | Elige una opción |
| --- | --- |
| Windows 10 u 11 x64 | [Instalador (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) o [Versión portátil (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe). Ambos incluyen .NET, el instalador de Android y el efecto de micrófono. |
| Android 8 o posterior | [Descargar APK](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| Desarrollo | [SharedMic SDK y ejemplos](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Instalación en Windows.** Ejecuta `VoxLane-Setup.exe`, elige la carpeta de instalación y sigue los pasos del asistente. Para usar la versión portátil, abre `VoxLane.exe` directamente.

Los archivos de Windows no tienen firma digital. En PowerShell, compara el valor SHA-256 de `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` con las [sumas de comprobación de la versión](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt). Si instalaste VoxLane con un MSI, actualízalo desde la aplicación. Las compilaciones automáticas de prueba usan una clave de firma temporal para Android.

## Actualizaciones a partir de la versión 1.1

Si usas la versión 1.0, descarga la última versión para Windows y Android desde la [página de versiones](https://github.com/CovERUshKA/VoxLane/releases/latest) e instala ambas aplicaciones manualmente.

A partir de entonces, cada aplicación busca actualizaciones 15 segundos después de iniciarse y cada 6 horas mientras siga abierta. En el PC, haz clic en **Actualizar**. En Android, toca el número de versión debajo de **VoxLane**. Ahí puedes desactivar la búsqueda automática, comprobar si hay novedades e iniciar la descarga. Desconecta el móvil del PC antes de instalar y confirma la instalación en cada dispositivo.

## Primera conexión

1. Abre VoxLane en el PC y conecta el móvil a la misma red de confianza. El PC puede estar conectado por Ethernet. Si el firewall de Windows solicita permiso, permite el acceso en redes privadas.
2. **Elige la entrada de voz del juego.** En **Micro del juego**, selecciona la opción **APO** correspondiente a un micrófono con MixDeckMic v2. Para configurar el efecto, abre **Ajustes APO → Elegir micrófono y gestionar APO**. En el juego, elige el mismo dispositivo de grabación. Si ya tienes VB-CABLE y solo quieres transmitir el audio del móvil, selecciona **CABLE Output** en VoxLane y en el juego.
3. Conecta los auriculares al móvil. Para escuchar en estéreo, selecciona **Teléfono** en **Micrófono**. Si quieres recibir el sonido del PC, activa **Audio de Windows** en Android antes de conectarte.
4. En la aplicación de Android, pulsa **Escanear código QR**. Escanea el código de la [pantalla de vinculación](../../docs/assets/screens/es/pairing.png) de tu PC, pulsa **Conectar** y permite el acceso al micrófono. Usa el código que muestra tu aplicación en ese momento. Las capturas contienen datos de ejemplo.
5. En el PC, abre **Audio de Windows**, elige la salida que utiliza el juego y activa el interruptor. Todo el sonido de esa salida, incluidas las notificaciones, se copia al móvil. El dispositivo original sigue reproduciendo el audio.

Usa auriculares para evitar acoples entre los altavoces del PC y el micrófono del móvil.

En Android 12 o posterior, elige **Teléfono** o **Bluetooth** antes o durante la sesión. Permite el acceso a dispositivos cercanos y activa las llamadas de los auriculares. Si se desconectan, VoxLane usa el micrófono y el altavoz del teléfono sin perder la conexión al PC. Se conserva el estado de silencio. Al reconectar los auriculares, volverá a Bluetooth salvo que hayas elegido Teléfono. Para estéreo, usa el micro del teléfono.

## Conexión con un toque desde Android (opcional, 1.3.0)

1. Con el teléfono desconectado, abre **Ajustes** en VoxLane para Windows. Activa **Iniciar al entrar en Windows** y **Minimizar a la bandeja del sistema**. En **Conexión rápida**, pulsa **Crear código QR** para generar un código independiente.
2. En VoxLane para Android, pulsa **Escanear código QR**, escanea ese código y elige **Recordar PC**. Para los Galaxy Buds, selecciona en el PC la salida de audio del juego, activa **Enviar audio de Windows** en los ajustes para el teléfono guardado y habilita **Audio de Windows** en Android.
3. Pulsa **Conectar**, concede los permisos y desconéctate. Pulsa **Añadir a los ajustes rápidos** (Android 13+) o edita los ajustes rápidos para añadir VoxLane manualmente. Toca el botón de VoxLane para conectarte y desbloquea el teléfono si se te pide. Tócalo de nuevo para desconectarte.

No compartas el código. Si cambia la IP del PC, vuelve a escanear el código de los ajustes del PC. Allí también puedes elegir **Revocar acceso**. Para salir, haz clic derecho en el icono de la bandeja y elige **Salir**.

## Uso con MixDeck

VoxLane y [MixDeck 1.3 o posterior](https://github.com/CovERUshKA/MixDeck/releases/latest) se instalan de forma independiente. Cierra las versiones antiguas de MixDeck que solo admiten un cliente. Si ya tienes el efecto v2 configurado, déjalo activo. Ejecuta las dos aplicaciones con la misma cuenta de Windows y el mismo nivel de permisos, preferiblemente sin privilegios de administrador.

Activa **Enviar al micro** y **Atenuación automática** en MixDeck. El detector de voz recibe la señal del móvil después de aplicar la ganancia y la **Puerta de ruido** de VoxLane, pero antes del control **Voz durante la reproducción** de MixDeck. Ajusta **Reducción de la música** y **Umbral de voz** en MixDeck. Cuando el móvil está en silencio, el efecto puede seguir reaccionando al micrófono original. El volumen de la música que escuchas en el PC se regula por separado.

**Qué se silencia.** `Ctrl+Alt+M` activa o silencia la voz del móvil. Las demás fuentes pueden seguir oyéndose. Aunque desactives **Mezclar el micrófono original**, el micrófono original vuelve a oírse cuando silencias o desconectas el móvil. Para dejar de transmitir por completo, silencia la entrada de voz en el juego.

## Un efecto para varias aplicaciones

Hasta 16 fuentes locales pueden compartir el efecto en una misma sesión de Windows. Envían audio mediante una canalización con nombre restringida al usuario actual. Tanto VoxLane como MixDeck pueden iniciar el proceso auxiliar automáticamente. Este se cierra poco después de que se desconecte la última fuente. El SDK permite enviar audio PCM y consultar el estado y los niveles. Las aplicaciones cliente no reciben el audio sin procesar del micrófono.

- [Primeros pasos, paquete NuGet y C#](../../SDK/README.md)
- [Ejemplo en Python](../../SDK/samples/python/tone.py) · [Protocolo](../../SDK/PROTOCOL.md) · [Licencia MIT del SDK](../../SDK/LICENSE)

El efecto necesita un dispositivo de grabación compatible y activo con los efectos de audio de Windows habilitados. El procesamiento puede fallar si el controlador ya ocupa la ranura del efecto o si una aplicación usa captura sin procesar o determinados modos exclusivos. La configuración conserva los efectos de terceros.

Modificar el APO requiere una autorización de administrador aparte y reinicia el servicio de audio de Windows. Al desinstalar VoxLane, el efecto compartido permanece instalado. Retíralo desde sus ajustes solo cuando ninguna otra aplicación lo necesite.

## Más información

[Solución de problemas](../Setup.md) · [Seguridad y privacidad](../../SECURITY.md) · [Compilación y pruebas](../Build.md) · [Avisos de componentes](../../THIRD_PARTY_NOTICES.md) · [Historial de versiones](../../CHANGELOG.md)

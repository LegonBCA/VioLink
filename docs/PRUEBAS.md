# Compatibilidad y pruebas

## Resultados de la versión 1.0.4

En Windows 10 x64 pasaron 87 comprobaciones automatizadas con datos de prueba. Se simularon los nombres e identificadores de los mandos y se verificó la interfaz sin activar el Bluetooth ni modificar conexiones reales. Quedan pendientes la identificación con mandos físicos en esta versión, el emparejamiento desde cero con la LG SJ1 y la comprobación del asistente nativo con un equipo real.

La versión 1.0.2 pasó 8 comprobaciones del entorno Bluetooth y una prueba de instalación y desinstalación aislada. La reconexión de audio se validó con una barra ya vinculada en esa versión. Las pruebas físicas del mando se hicieron con la versión 1.0.0.

| Comprobación | Resultado |
| --- | --- |
| Windows 10 Pro x64, compilación 19045 y adaptador Realtek | Detección correcta |
| Imágenes de mandos en 1.0.4 | Se probaron nombres, identificadores HID y Bluetooth, mandos con el mismo nombre, miniaturas de búsqueda y lista, vista principal, galería y selección individual. Se probaron la importación de PNG y JPEG y la vuelta a la detección automática. |
| Vinculación simulada en 1.0.3 | Se verificaron la selección de un accesorio ya guardado, resultados tardíos de Windows, nombres repetidos, cancelación, petición de PIN, comparación de códigos y disponibilidad del asistente. |
| Reconexión de una barra de sonido LG SJ1 ya vinculada | El controlador rechazó la petición anterior con el error 0x80070490. Aceptó la petición corregida y Windows confirmó el enlace y la salida estéreo activa. |
| Xbox Wireless Controller, Bluetooth LE | Windows informó el estado desconectado y después conectado al encender el mando |
| Batería del mando | Se leyó el porcentaje del accesorio conectado y la última lectura en reposo |
| Desconexión individual del mando | Confirmada por Windows con el emparejamiento intacto |
| Intento de conexión con el mando apagado | El estado permaneció desconectado. Se requiere el encendido físico |
| Descubrimiento clásico y LE | Se detectaron dispositivos cercanos y se detuvo la búsqueda sin vincularlos |
| Instalador | Se probó el MSI de ensayo con identidad y carpetas aisladas. Se comparó el ejecutable, se revisaron ambos accesos y se comprobó la desinstalación |
| Recuperación de preferencias | Pruebas de archivo truncado, escritura interrumpida y valores inválidos en carpetas temporales |
| Reanudación de Windows | Se simuló el aviso de reanudación con un adaptador real y se confirmó que el interruptor volvió a estar disponible sin cambiar la alimentación |
| Inicio con Windows | Se comprobó la conservación de ambas preferencias de inicio con accesos directos de prueba |
| Acciones simuladas | Se verificaron estados, espera agotada, confirmación de enlace, paneles, favoritos, preferencias, bandeja y avisos visuales de batería |
| Desconectar la barra de sonido, vincular y quitar accesorios reales, apagar la radio y avisos de batería baja | Pendientes de validación física |
| Windows 11 y otros adaptadores | Pendientes de prueba |

## Cómo repetir las pruebas

Desde la carpeta del proyecto en Windows x64, con PowerShell 7 y los requisitos de compilación instalados, ejecuta los comandos de forma independiente.

| Comando | Alcance |
| --- | --- |
| `./build.ps1 -Test` | Interfaz y estados simulados. Las capturas de ejemplo se guardan en build/checks. |
| `./build.ps1 -Test -Hardware` | Añade lectura de dispositivos y búsqueda. La captura local puede incluir nombres reales. |
| `./build.ps1 -Probe` | Consulta local del adaptador, los perfiles de audio y el estado de dispositivos vinculados. |
| `./build.ps1` | Genera la aplicación y el instalador. |
| `./tests/Installer.ps1` | Instala y retira un paquete de prueba temporal, sin reemplazar VioLink. |
| `./build.ps1 -ControllerCheck` | Compila una utilidad de diagnóstico para un único mando Xbox LE. |

`build/ControllerCheck.exe` consulta el mando. La opción `--connect-xbox` intenta conectar el mando ya encendido. La opción `--cycle-xbox` solicita una desconexión real y luego intenta reconectar. Esta última interrumpe la entrada y puede requerir volver a pulsar el botón Xbox. Úsala con el juego cerrado. Ninguna de estas opciones elimina la vinculación.

## Implementación

La enumeración usa DeviceInformation y DeviceWatcher. VioLink utiliza [vinculación personalizada](https://learn.microsoft.com/en-us/windows/apps/develop/devices-sensors/pair-devices) y vuelve a consultar la lista de equipos guardados incluso si Windows devuelve un error genérico. Comprueba la identidad mediante el identificador, la dirección o un contenedor inequívoco. El PIN introducido no se guarda en preferencias ni en el registro de errores. El [asistente de Windows](https://learn.microsoft.com/en-us/windows/win32/api/bluetoothapis/nf-bluetoothapis-bluetoothauthenticatedeviceex) requiere un clic adicional y solo se ofrece para determinados errores de Bluetooth clásico con una dirección válida. Ningún reintento elimina la vinculación ni reinicia el adaptador.

La lectura de batería usa las propiedades de Windows y los servicios GATT disponibles. Las solicitudes de enlace se verifican con el estado que reporta Windows.

Para audio clásico se usa la topología de MMDevice del contenedor seleccionado. Tanto la [reconexión](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/ksproperty-oneshot-reconnect) como la [desconexión](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/ksproperty-oneshot-disconnect) usan KSPROPERTY_TYPE_GET sin datos. Las pruebas comprueban el tipo, identificador y conjunto de propiedades de ambas solicitudes. En perfiles compatibles se puede solicitar la activación de servicios ya instalados. No se incluyen controladores de audio ni ecualizador.

En Bluetooth LE, Windows puede conservar un enlace por el uso de HID u otros clientes GATT. El método adicional de desconexión individual usa una operación no documentada de BthPort. Solo se habilita si coincide la huella SHA-256 del controlador comprobado en Windows 10, versión 10.0.19041.3636. Una actualización del sistema puede cambiar la huella. En ese caso, solo se liberan las conexiones de VioLink y se consulta el estado efectivo. La aplicación no modifica el controlador ni deshabilita dispositivos PnP.

## Referencias técnicas

- [Identificadores de mandos usados como referencia en SDL](https://github.com/libsdl-org/SDL/blob/main/src/joystick/usb_ids.h)
- [Agrupación de los dispositivos de Windows por contenedor](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/devpkey-device-containerid)

- [Dispositivos y propiedades de Windows](https://learn.microsoft.com/windows/apps/develop/devices-sensors/device-information-properties)
- [Cliente Bluetooth GATT](https://learn.microsoft.com/windows/apps/develop/devices-sensors/gatt-client)
- [Topología de audio Bluetooth descrita por ToothTray](https://github.com/m2jean/ToothTray)
- [Operación de desconexión LE documentada por el proyecto Bluetooth Device Actions](https://github.com/ramensoftware/windhawk-mods/blob/main/mods/bluetooth-device-actions.wh.cpp)
- [WiX Toolset 3.14.1, herramienta de compilación](https://www.nuget.org/packages/WiX/3.14.1)

## Versión 1.0.5

Pasaron 96 comprobaciones automatizadas con datos simulados. Se probaron descarga, carga, batería completa, errores, informes incompletos y la preferencia de lectura ampliada. La lectura con un DualSense físico está pendiente. Referencias del protocolo en [SDL](https://github.com/libsdl-org/SDL/blob/main/src/joystick/hidapi/SDL_hidapi_ps5.c), [Linux](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c) y [DualSense Explorer](https://github.com/nondebug/dualsense/blob/main/dualsense-explorer.html).

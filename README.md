# VioLink 1.0.6

Gestor Bluetooth para Windows 10 y 11 de 64 bits. Permite buscar, vincular y administrar accesorios desde una ventana o desde la bandeja del sistema. La interfaz está en español.

La versión 1.0.6 corrige el ajuste de la ventana maximizada para que el contenido inferior quede dentro del área visible sobre la barra de tareas. También muestra el nivel aproximado y el estado de carga del DualSense conectado por Bluetooth. Distingue las imágenes de Switch Pro, Xbox, DualSense, DualShock 4 y Joy-Con. También puedes elegir una foto para cada accesorio.

![VioLink con un Switch Pro seleccionado junto a mandos de PlayStation y Xbox](docs/switch-pro.png)

*Captura con datos de demostración. Las ilustraciones representan familias de mandos. El acabado y el color pueden variar.*

## Instalación

Abre **VioLink-Setup.exe** para instalar la aplicación en tu cuenta. El instalador incorpora el paquete de Windows Installer y ofrece un acceso directo al escritorio. También puedes abrir directamente **VioLink.exe** sin instalarlo.

Necesitas un adaptador Bluetooth compatible, Windows x64 desde la compilación 19041 y .NET Framework 4.8. El instalador y la aplicación se distribuyen sin firma digital. Comprueba el origen de los binarios y sus sumas SHA-256.

## Uso

1. El interruptor Bluetooth de la barra superior controla el adaptador del PC. Apagarlo afecta a todos los periféricos y requiere confirmación.
2. Para vincular por primera vez, pon el accesorio en modo de emparejamiento y pulsa **Añadir dispositivo** o **Ctrl + N**. La búsqueda dura 45 segundos. Elige **Vincular** y atiende los avisos de VioLink y Windows. Confirma los códigos solo si coinciden. Si falla la solicitud con un equipo Bluetooth clásico, puede aparecer **Usar asistente de Windows** para volver a intentarlo con ese equipo.
3. Elige un accesorio a la izquierda. Usa **Conexión** para solicitar el cambio individual. El estado mostrado sigue la confirmación de Windows. Si no se confirma, revisa la alimentación y si el accesorio está conectado a otro equipo.
4. La estrella ordena los favoritos al principio. En **…** puedes cambiar el nombre local, la ilustración, la reconexión automática o quitar la vinculación. Quitar la vinculación también la elimina en Windows.
5. El engranaje abre los ajustes de inicio, bandeja y avisos. **F5** actualiza el adaptador y los dispositivos. **Esc** descarta mensajes y cierra paneles.
6. El clic izquierdo sobre el icono de la bandeja muestra la aplicación. Con el derecho puedes gestionar enlaces o **Salir**. De forma predeterminada, cerrar la ventana la deja en la bandeja.

## Batería del DualSense

VioLink consulta cada 30 segundos los informes Bluetooth del mando Sony que coincide con el contenedor del dispositivo. Muestra el punto medio del intervalo indicado por el mando. Si no obtiene una lectura válida, consulta la batería de Windows. La ilustración manual no cambia el hardware consultado.

La opción **… → Lectura ampliada de batería** está activada de forma predeterminada. Permite solicitar los informes completos mediante la lectura de calibración. Si cambia la compatibilidad con un juego, desactívala, guarda y vuelve a conectar el mando. El indicador de carga requiere que el mando siga conectado por Bluetooth.

## Imagen de cada mando

VioLink busca el identificador de fabricante y producto que Windows asocia al dispositivo y después consulta su nombre Bluetooth. Un alias local no cambia la detección. Los mandos sin identificar reciben una ilustración morada genérica.

En **… → Imagen del dispositivo**, pulsa la miniatura para abrir la galería. Elige un modelo o **Cargar imagen…** y pulsa **Guardar cambios**. Para volver a detectar la imagen, elige **Automática**. La elección se guarda por accesorio, incluso si dos mandos tienen el mismo nombre.

Puedes importar archivos PNG o JPEG de hasta 12 MB, 32 megapíxeles y 10 000 píxeles por lado. La app guarda una copia en la carpeta local de VioLink, dentro de `images`. El original queda intacto. Las copias se conservan al cambiar de imagen y al desinstalar.

## Mando Xbox y otros dispositivos

- Si la barra LG SJ1 ya figura en **Mis dispositivos**, selecciónala y activa **Conexión**. Para vincularla por primera vez, pulsa **F** en la barra hasta que la luz de Bluetooth parpadee. Si solicita el PIN, el [manual de LG, página 17](https://gscs-b2c.lge.com/open/downloadFile?fileId=4tt07j88mImbD2RtNgWw#page=17) indica **0000**. La luz queda fija al conectarse.
- El mando Xbox por Bluetooth LE puede apagarse al desconectar. Pulsa el botón Xbox para volver a encenderlo. La app no puede despertar un accesorio apagado. Al volver a estar disponible, Windows puede reconectarlo por su cuenta.
- Las conexiones de audio clásico se solicitan para los perfiles del contenedor elegido. Otros dispositivos clásicos solo admiten ciertos perfiles ya instalados. La respuesta depende del controlador y del propio periférico.
- La conexión LE usa los servicios GATT. Al desconectar se liberan los recursos de la aplicación. El modo de desconexión LE adicional solo se habilita en el controlador de Windows que se verificó en pruebas. En otras versiones, Windows puede conservar la conexión. Consulta [compatibilidad y pruebas](docs/PRUEBAS.md).
- La reconexión es opcional por accesorio, con al menos 70 segundos entre intentos. Si desconectas manualmente, se pausa hasta que conectes desde VioLink o reinicies la app. El sistema y otras aplicaciones mantienen sus propias reglas.
- El nivel de batería aparece cuando el dispositivo o Windows lo proporcionan. Si está desconectado, la última lectura se identifica como tal. Los avisos de batería baja se activan al 20 % y se rearman por encima del 25 %.

## Datos locales y desinstalación

La aplicación guarda en `%LOCALAPPDATA%\VioLink` las preferencias, los identificadores necesarios y un registro local de errores técnicos sin nombres de accesorios. No necesita una cuenta ni incluye telemetría. Iniciar con Windows crea un acceso directo en la carpeta Inicio de la cuenta.

VioLink conserva una copia de las preferencias anteriores en `settings.xml.bak`. Si una escritura se interrumpe, intenta leer el último archivo válido al iniciar. Cuando el adaptador tarda en aparecer, la aplicación vuelve a buscarlo cada cinco segundos. Tras reanudar el PC, vuelve a consultar el adaptador y los accesorios sin encender el Bluetooth por su cuenta.

Para desinstalar, elige **Salir** en la bandeja y quita VioLink desde Aplicaciones de Windows. El paquete elimina el programa y sus accesos directos. Las preferencias se conservan para una reinstalación. Con la edición portátil, desactiva el inicio automático antes de mover o borrar el ejecutable.

## Compilar

En Windows x64, instala Visual Studio Build Tools con el compilador Roslyn de C#, .NET Framework 4.8 y el SDK de Windows 10 u 11 con Windows.winmd. Desde la raíz, utiliza PowerShell 7.

```powershell
./build.ps1 -Test
./build.ps1
./tests/Installer.ps1
```

La primera compilación del instalador descarga WiX 3.14.1 desde NuGet y verifica su SHA-256. El resultado está en `build/`. Los recursos se integran en el ejecutable. La carpeta de compilación contiene también dependencias y archivos intermedios. Distribuye solamente los binarios de VioLink y las sumas de comprobación. La prueba del instalador registra y retira un MSI de prueba por usuario con accesos directos aislados.

GitHub Actions compila y conserva un artefacto en cada ejecución. El flujo no publica versiones ni envía información Bluetooth. Los recursos gráficos y sus instrucciones de generación están en [assets](assets/GENERACION.md). El repositorio no incorpora código de FxSound.

[English overview](docs/EN.md) · [Pruebas y compatibilidad](docs/PRUEBAS.md)

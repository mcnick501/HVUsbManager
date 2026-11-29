# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Da los dispositivos USB de un host Windows con Hyper-V a tus máquinas virtuales — desde una ventana sencilla.

## ⚠️ Úselo bajo su propia responsabilidad

El programa hace cambios reales en el host: pone discos USB fuera de línea y los asigna a VM, comparte dispositivos USB por la red (TCP 3240), cambia reglas del firewall y crea tareas programadas que se ejecutan como SYSTEM.

- Haga una copia de seguridad de los datos de los discos que asigne.
- Pruébelo primero en un host o VM que no sea crítico.

El software se proporciona «tal cual», sin garantía de ningún tipo. El autor no se hace responsable de pérdidas de datos, interrupciones ni otros daños derivados de su uso. Consulte [LICENSE](LICENSE).

## Qué hace

- **Discos y memorias USB → passthrough.** El disco se pone fuera de línea en el host y se añade a la VM como disco SCSI. Funciona con cualquier invitado (Windows, Linux, Home Assistant OS) sin software dentro de la VM. La VM puede estar en marcha.
- **Cualquier otro dispositivo USB → USB/IP.** Llaves de licencia, memorias Zigbee/Z-Wave, adaptadores serie, etc. se comparten por red con [usbipd-win](https://github.com/dorssel/usbipd-win). El programa muestra comandos listos para copiar en la VM.
- **Asignaciones permanentes.** Los discos se reconocen por su número de serie y vuelven a la misma VM tras un reinicio, un corte de luz o al volver a conectarlos — aunque cambie la numeración.
- **Funciona en segundo plano.** Inicio opcional con Windows en la bandeja, actualización automática al conectar o desconectar USB.
- **12 idiomas** + tus propias traducciones.

## Requisitos

- Windows Server 2016 / 2019 / 2022 / 2025, o Windows 10/11 Pro/Enterprise con Hyper-V y las herramientas de administración de Hyper-V.
- .NET Framework 4.5 o posterior (ya incluido en Windows).
- Privilegios de Administrador (el programa los pide solo).
- Solo para USB/IP: usbipd-win en el host (el programa puede instalarlo) y un cliente USB/IP dentro de la VM.

## Instalación

1. Descomprime y ejecuta `HVUsbManager.exe`.
2. La primera vez Windows puede bloquearlo: clic derecho → Propiedades → **Desbloquear**, o SmartScreen → *Más información* → *Ejecutar de todas formas*.
3. Al activar una opción de inicio, el programa ofrece copiarse a `C:\Program Files\HVUsbManager\` — responde **Sí** (recomendado por seguridad).

## Discos USB (passthrough)

1. Abre **Discos USB** y selecciona el disco.
2. Elige la VM y pulsa **Conectar a la VM**.
3. Para devolverlo al host, pulsa **Desconectar de la VM**. Expúlsalo antes dentro de la VM.

Desconecta siempre desde el programa — si lo quitas en el Administrador de Hyper-V, se volverá a conectar automáticamente. Un disco desenchufado aparece como **Ausente**; uno enchufado pero no en su VM aparece como **Pendiente**, con el botón **Reconectar**.

## Otros dispositivos USB (USB/IP)

1. Abre **Dispositivos USB/IP**. Si falta usbipd-win, pulsa **Instalar usbipd-win**.
2. Selecciona el dispositivo y pulsa **Share**. (**Force** solo para dispositivos que retiene el host, p. ej. teclados.)
3. En **Conexión desde la VM**, elige la VM y el invitado Windows o Linux, pulsa **Copiar comandos** y ejecútalos en la VM.
4. **Firewall solo para esta VM** abre TCP 3240 solo para la IP de esa VM.

**Conexión automática:** selecciona el dispositivo y la VM y pulsa **Conexión automática a [VM]**. En una VM Windows pide las credenciales de administrador de la VM (no se guardan), instala usbip-win2 en la VM si falta (mediante PowerShell Direct), conecta el dispositivo y lo configura para reconectarse en cada arranque. En una VM Linux abre una ventana SSH que hace lo mismo.

El Share se mantiene tras reiniciar el host. El BusId es el puerto USB físico — si cambias de puerto, vuelve a compartir.

## Ajustes

- **Idioma** — automático o uno de los 12; **Exportar plantilla de traducción** para uno nuevo.
- **Iniciar con Windows** — se abre oculto en la bandeja al iniciar sesión, sin aviso de UAC.
- **Cerrar a la bandeja** — la X oculta la ventana; salir desde el icono de la bandeja.
- **Restaurar tras reinicio o corte de luz** — tarea como SYSTEM 1 minuto tras el arranque, aunque nadie inicie sesión.
- **Reconectar automáticamente** — cuando se vuelve a conectar un disco guardado.
- **Iniciar las VM que quedaron apagadas** — tras la restauración, arranca las VM con Automatic Start Action que no arrancaron por falta de disco.

## Archivos y línea de comandos

| | |
|---|---|
| Ajustes y asignaciones guardadas | `C:\ProgramData\HVUsbManager\config.json` |
| Registro de restauración al inicio | `C:\ProgramData\HVUsbManager\restore.log` |
| Idiomas adicionales | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Tareas programadas | Programador de tareas → `HVUsbManager` |

- `HVUsbManager.exe --restore` — restaurar las asignaciones sin ventana.
- `HVUsbManager.exe --tray` — iniciar oculto en la bandeja.
- `HVUsbManager.exe --lang=es` — abrir en un idioma concreto.
- `HVUsbManager.exe --demo` — probar la interfaz con datos de ejemplo; no se cambia nada.

## Conviene saber

- El host y la VM no pueden usar un disco passthrough a la vez.
- Home Assistant OS no tiene cliente USB/IP; para Zigbee/Z-Wave suele ser más fiable un coordinador de red.
- Si algo falla tras un reinicio, revisa primero `restore.log`.
- Las memorias USB normales suelen ser *medios extraíbles*, y Windows no permite passthrough para ellas. El programa las marca como **Extraíble** y te envía a USB/IP. Los discos duros y SSD USB externos normalmente funcionan con passthrough.

## Apoyo ☕

HV USB Manager es gratuito. Si le ahorró tiempo, puede [invitarme a un café](https://ko-fi.com/nikolaosmakrygennis). Errores e ideas en [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Uso gratuito, también en el trabajo, pero no se permite venderlo. Consulte [LICENSE](LICENSE).

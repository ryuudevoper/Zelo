<div align="center">

<img src="docs/imagens/zelo.png" width="96" height="96" alt="Logo de Zelo">

<h1>Zelo</h1>

<p><b>Diagnóstico, salud, limpieza y optimización del PC con Windows, explicando cada paso.</b></p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/actions/workflows/ci.yml"><img alt="Validación continua" src="https://img.shields.io/github/actions/workflow/status/ryuudevoper/Zelo/ci.yml?branch=main&label=validaci%C3%B3n%20continua&logo=github&style=flat-square"></a>
<a href="LICENSE"><img alt="Licencia MIT" src="https://img.shields.io/badge/licencia-MIT-1f6feb?style=flat-square"></a>
<img alt="Windows 10 y 11" src="https://img.shields.io/badge/plataforma-Windows%2010%20%7C%2011-555b66?style=flat-square">
<img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white&style=flat-square">
<img alt="C# 14" src="https://img.shields.io/badge/C%23-14-178600?style=flat-square">
<img alt="WPF" src="https://img.shields.io/badge/interfaz-WPF-0e7490?style=flat-square">
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><img alt="Última versión" src="https://img.shields.io/github/v/release/ryuudevoper/Zelo?label=versi%C3%B3n&color=d97706&style=flat-square"></a>
</p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><b>Descargar</b></a>
&nbsp;·&nbsp;
<a href="https://hub.nyxz.vip"><b>Instalar con Nyxz Hub</b></a>
&nbsp;·&nbsp;
<a href="https://nyxz.vip/es/zelo/">Sitio web</a>
&nbsp;·&nbsp;
<a href="#compilar">Compilar</a>
</p>

<p><a href="README.md">Português</a> &nbsp;|&nbsp; <a href="README.en.md">English</a> &nbsp;|&nbsp; <b>Español</b></p>

<br>
<img src="docs/imagens/zelo-demo.gif" width="860" alt="Animación con la apertura de Zelo y las páginas Visión general, Seguridad, Sensores, Limpieza, Optimizaciones y Herramientas">

<p><sub>Si Zelo te ayudó, deja una estrella en el repositorio: así más gente encuentra el proyecto.</sub></p>

</div>

---

Zelo muestra lo que hay dentro del PC, revisa la salud de cada pieza, descubre por qué se colgó, mide los FPS en juegos, actualiza controladores y programas, limpia lo que sobra y aplica ajustes que se pueden deshacer. Cada elemento dice qué se encontró, por qué importa y qué hacer.

Código abierto (MIT), sin cuenta, sin anuncios y sin recopilar datos. En español, inglés y portugués, con un icono junto al reloj que muestra las temperaturas.

<table>
<tr>
<td width="50%"><img src="docs/imagens/overview.png" alt="Página Visión general, con la estrella mostrando el estado del PC"></td>
<td width="50%"><img src="docs/imagens/security.png" alt="Página Seguridad y privacidad"></td>
</tr>
<tr>
<td><img src="docs/imagens/sensors.png" alt="Página Sensores"></td>
<td><img src="docs/imagens/tools.png" alt="Página Herramientas"></td>
</tr>
</table>

## Funciones

### Diagnóstico

| Página | Qué incluye |
|---|---|
| **Visión general** | Procesador, placa base, BIOS, RAM módulo por módulo, tarjeta gráfica, monitores, discos, particiones y red. Exporta un informe en HTML. |
| **Salud** | Discos (SMART, desgaste, temperatura, errores), espacio libre, batería, antivirus, apagados inesperados, pantallas azules, errores de hardware (WHEA), temperaturas, RAM sin XMP/EXPO, monitores por debajo de su frecuencia máxima, dispositivos con fallos, TRIM, Windows desactualizado, vida útil del SSD (cuánto de la escritura prevista ya se usó y cuánto queda al mismo ritmo) y controlador de vídeo antiguo, con el enlace oficial del fabricante. |
| **Fallos** | Línea de tiempo de 90 días con pantallas azules, apagados, errores de hardware y de disco y reinicios del controlador de vídeo. Lee los minidumps de las pantallas azules y señala el controlador sospechoso, con el código explicado. |
| **Sensores** | Temperatura, uso, frecuencias, ventiladores y consumo en tiempo real, con mínimo y máximo. |
| **Historial** | Temperatura y uso de las últimas 24 horas, 7 o 30 días. Avisa cuando el procesador o la tarjeta gráfica se calientan demasiado, cuando el disco del sistema se llena o cuando Windows marca un disco en riesgo. Puede vigilar con Zelo cerrado. |
| **Juegos y FPS** | FPS, media, 1% y 0,1% low y gráfico de tiempo de fotograma en juegos DirectX 9 a 12, medidos con los eventos de Windows (el mismo método de PresentMon), sin inyectar nada en el juego. Overlay, grabación de partidas con atajos y perfiles por juego. |
| **Benchmark** | Procesador, memoria y disco con historial, y prueba de estabilidad que se detiene sola por temperatura. |
| **Red** | Ping, variación y pérdida hasta el router, internet y un servidor elegido, con diagnóstico de dónde está el problema. Muestra cuánto descarga y envía cada programa. Compara servidores DNS. |
| **Seguridad** | Defender, protección contra alteraciones, firewall, Arranque seguro, TPM, BitLocker, UAC, integridad de memoria, SmartScreen, Escritorio remoto, SMB 1.0 y cuentas de administrador. Lista qué programas usaron la cámara, el micrófono y la ubicación. |
| **Programas sospechosos** | Tareas programadas, servicios, programas de inicio y abiertos, y extensiones de los navegadores, con el motivo de cada alerta: sin firma digital, ejecutándose desde una carpeta temporal, comando oculto, extensión con acceso a todos los sitios. La consulta en VirusTotal envía solo el código del archivo, nunca el archivo. |
| **Energía y batería** | Desgaste, ciclos, autonomía y capacidad a lo largo del tiempo. Qué despertó el PC, qué dispositivos pueden despertarlo (con opción de bloquear y permitir) y qué impide la suspensión. |

### Mantenimiento y optimización

| Página | Qué incluye |
|---|---|
| **Controladores** | Versión y fecha de todos los controladores, dispositivos con problemas explicados y actualización por Windows Update. |
| **Programas** | Actualizar e instalar con winget, lista de instalados con fecha de último uso y desinstalación. |
| **Limpieza** | Temporales, cachés, caché de navegadores (sin tocar contraseñas ni historial), instaladores olvidados, Windows Update, shaders, Papelera, restos de programas, archivos grandes sin uso y duplicados. |
| **Espacio en disco** | Mapa en bloques de lo que ocupa espacio, carpeta por carpeta, con lista navegable por teclado. |
| **Herramientas** | SFC y DISM con progreso y resultado explicado, copia y restauración de controladores, y pruebas de pantalla (píxeles muertos), teclado, ratón (frecuencia real en Hz y botones), sonido (izquierda y derecha) y micrófono. Kit de formateo: guarda en una carpeta la lista de programas de winget, los controladores, los ajustes y las preferencias, y reinstala todo después de formatear. |
| **Optimizaciones** | 22 ajustes separados en Seguro, Moderado y Arriesgado, cada uno con su beneficio y efecto secundario. Todos se pueden deshacer. |
| **Inicio** | Lo que se abre con Windows y entradas rotas de programas ya eliminados. |
| **Ventiladores** | Curvas por temperatura con límites de seguridad y vuelta al modo automático al cerrar. |
| **Centro de cambios** | Todo lo que Zelo cambió y sigue vigente (ajustes, inicio, tareas, dispositivos que ya no despiertan el PC, programaciones), con deshacer uno por uno o todo a la vez. |

## Lo que no hace, a propósito

- **Limpiador de registro.** No acelera el PC y puede romper programas.
- **"Liberar RAM".** Windows ya usa la memoria libre como caché; vaciarla solo hace que todo vaya más lento después.
- **Desactivar antivirus, firewall, UAC o Windows Update.** La página Seguridad muestra el estado y abre la pantalla correcta de Windows; la decisión es tuya.
- **Sitios de "actualizador de controladores".** Los controladores vienen solo de Windows Update o del fabricante.
- **Ajustes populares sin efecto medido**, como NetworkThrottlingIndex.

## Instalar

**Desde GitHub**, en la página [Releases](https://github.com/ryuudevoper/Zelo/releases/latest):

| Archivo | Para quién |
|---|---|
| `Zelo-x.y.z-setup.exe` | Instalador con acceso en el menú Inicio y desinstalación desde Windows. |
| `Zelo-x.y.z-win-x64.exe` | Un solo archivo que se abre sin instalar. |
| `Zelo-x.y.z-win-x64-leve.zip` | Mucho más pequeño, pero necesita el [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |

`SHA256SUMS.txt` permite comprobar que la descarga es la misma que se publicó.

**Con [Nyxz Hub](https://hub.nyxz.vip)**, un lanzador que instala los programas y los mantiene actualizados. Instalado por el Hub, Zelo recibe las actualizaciones a través de él.

Zelo pide permisos de administrador al abrirse. Sin ellos, Windows no permite leer el SMART de los discos, los sensores, los archivos de pantallas azules y los controladores, ni aplicar ajustes. Si los rechazas, se abre en modo limitado.

El ejecutable todavía no tiene firma digital, así que SmartScreen puede mostrar "Windows protegió su PC". Haz clic en "Más información" y luego en "Ejecutar de todas formas", o compílalo tú mismo.

## Seguridad y privacidad

- Antes de cambiar el sistema, Zelo ofrece crear un punto de restauración de Windows. La casilla viene desmarcada y explicada; tú decides.
- El valor original de cada ajuste queda guardado y "Deshacer" devuelve exactamente lo que había.
- Los restos de programas y los archivos personales van a la Papelera. Solo la caché y los temporales se borran directamente.
- Toda acción que cambia algo queda registrada en `%LOCALAPPDATA%\Zelo\zelo.log`.
- Zelo solo se conecta cuando se lo pides: Windows Update, winget, prueba de red, búsqueda de nueva versión en GitHub y envío de comentarios.
- Los comentarios solo se envían al pulsar Enviar, después de marcar el consentimiento. Incluyen lo que escribiste y adjuntaste, más las versiones de Zelo y de Windows. La aplicación no guarda ningún token: el servidor del proyecto entrega el mensaje.
- El historial de temperaturas se queda en el PC y se borra a los 30 días.

## Línea de comandos

```powershell
Zelo.exe --saude --json | Out-Host
```

| Comando | Qué hace |
|---|---|
| `--saude [--json]` | Revisión de salud. Código de salida 0 (bien), 1 (atención) o 2 (crítico). |
| `--seguranca [--json]` | Estado de las protecciones de Windows. |
| `--falhas [--json]` | Pantallas azules, apagados y errores de hardware de los últimos 90 días. |
| `--limpar-seguro` | Limpia solo las categorías marcadas como Seguro. |
| `--relatorio [archivo]` | Informe HTML del PC. |
| `--backup-drivers [carpeta]` | Copia los controladores de terceros. |

## Compilar

Necesita el [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) en Windows 10 u 11 de 64 bits.

```powershell
git clone https://github.com/ryuudevoper/Zelo.git
cd Zelo
dotnet run --project src/Zelo
```

## Contribuir

Los errores y las ideas son bienvenidos desde la página **Enviar feedback** dentro de la aplicación o en las [issues](https://github.com/ryuudevoper/Zelo/issues). Lee [CONTRIBUTING.md](CONTRIBUTING.md) antes de abrir un pull request y [SECURITY.md](SECURITY.md) para problemas de seguridad.

## Firma de código

Firma gratuita proporcionada por [SignPath.io](https://about.signpath.io), certificado de [SignPath Foundation](https://signpath.org). Solo se firman archivos compilados por GitHub Actions a partir de este repositorio, con aprobación del mantenedor. Zelo no transfiere información a otros sistemas de la red salvo cuando la persona lo pide. Detalles en [docs/ASSINATURA.md](docs/ASSINATURA.md).

## Licencia

MIT. Consulta [LICENSE](LICENSE). Creado por RyuuDev, distribuido por [Nyxz](https://nyxz.vip/es/).

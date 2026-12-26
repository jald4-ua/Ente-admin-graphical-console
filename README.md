# Ente Admin

App de escritorio para Windows que administra los usuarios de tu Ente autohospedado.
Todo lo hace a través de la **CLI oficial de Ente** instalada en este equipo.
No se conecta a PostgreSQL, no toca archivos del servidor y no abre ningún puerto.

## Abrir la app

Haz doble clic en `dist\EnteAdmin.exe`. No necesita instalación ni permisos de administrador.
Mantén `EnteAdmin.settings.json` en la misma carpeta que el `.exe`.

Si quieres un acceso directo: clic derecho en `EnteAdmin.exe` → *Mostrar más opciones* → *Enviar a* → *Escritorio*.

## Qué puedes hacer

| Pantalla | Para qué sirve |
| --- | --- |
| **Estado** | Versión de la CLI, cuenta y servidor. Con *Comprobar servidor* pregunta si responden la web, la API y Silo. |
| **Usuarios** | Abrir un usuario, ver la lista, cambiar cuota o vencimiento, quitar la verificación en dos pasos o las passkeys, y eliminar una cuenta. |
| **Mi cuenta** | Espacio usado, dispositivos conectados, verificación en dos pasos, código por correo, cambio de correo, clave de recuperación, familia, recomendaciones, sesiones de este equipo y Ente Locker. |
| **Fotos** | Álbumes, búsqueda con filtros, descargas, duplicados, fotos parecidas, personas, lugares, categorías, subidas de invitados, recuerdos y resumen del año. |
| **Copias** | Copia de tus fotos en una carpeta y copia cifrada de tus códigos de Ente Auth. |
| **Códigos 2FA** | Servicios que tienes en Ente Auth. |
| **Herramientas** | Correo de prueba del servidor, notas de un solo uso y comentarios para Ente. |

*Mi cuenta*, *Fotos*, *Copias* y *Códigos 2FA* trabajan solo con tu cuenta (`oracle-ente`). Las fotos de otras personas están
cifradas con su propia clave y nadie más puede verlas, tampoco quien administra el servidor.

### Cómo se aplica un cambio

1. La app enseña un resumen con lo que va a pasar y la orden exacta. El botón marcado al abrirlo es *Cancelar*.
2. Con los duplicados y las subidas de invitados, antes hace un ensayo sin tocar nada y te dice cuántos archivos cambiarían.
3. Con los usuarios, vuelve a leer sus datos antes de escribir. Si cambiaron desde tu revisión, no escribe nada.
4. Al terminar comprueba el resultado. Nunca repite un cambio por su cuenta.

La cuota y el vencimiento van por separado: cambiar uno nunca envía el otro.
Para eliminar una cuenta hay que escribir su correo, y la app no permite eliminar la cuenta con la que administras el servidor.

### La ventana de la CLI

Las contraseñas, los códigos y la clave de recuperación solo se escriben o se ven en una ventana negra aparte, la de la CLI.
La app no lee lo que pasa en ella ni lo guarda.

### Cosas que conviene saber

- **La lista de usuarios, quitar accesos y eliminar cuentas piden un inicio de sesión de hace menos de 10 minutos.**
  Es una regla del servidor de Ente. Abrir un usuario por su correo y cambiar su cuota o vencimiento no tiene ese límite.
- **La copia de fotos** guarda los originales sin cifrar. Puedes detenerla y continuar otro día. No incluye la configuración ni la
  base de datos del servidor, así que no sirve para reconstruirlo.
- **Ver las fotos** (búsqueda, duplicados, parecidas y recuerdos): se cargan solo las que tienes en pantalla, una a una, porque la
  CLI no ofrece miniaturas y hay que bajar cada original. Pulsa **Lista** si prefieres la tabla. No ocupan espacio: el original se
  borra en cuanto se lee y la foto queda en caché en la memoria (hasta 400 MB, versiones reducidas) mientras la app está abierta.
  Al cerrarla desaparece todo. Si se cierra de golpe, el posible resto se borra la próxima vez que la abras.
- **No se cargan solas** los vídeos ni los archivos de más de 60 MB (estos últimos, con **Ampliar**). Las fotos HEIC necesitan
  «Extensiones de imagen HEIF» y «Extensiones de vídeo HEVC» de Microsoft Store. Las subidas de invitados no se pueden ver antes de
  aprobarlas: la CLI no lo permite.
- **Solo funciona una tarea de fotos a la vez.** Es un límite de la CLI; la app te dice cuál está en marcha.
- **Personas, categorías y fotos parecidas** necesitan el aprendizaje automático activado en la app Ente Photos.
- **Lugares, recuerdos y resumen del año** descargan la primera vez unos 7 MB de los servidores públicos de Ente.
- **Las notas de un solo uso y los comentarios** usan los servicios públicos de Ente, no tu servidor.
- **Ente Auth y Ente Locker** necesitan su propia sesión. La app te ofrece iniciarla cuando hace falta.
- **1 GB son 1024 MB**, igual que en Ente.
- **El vencimiento es a las 00:00 del día elegido**, hora de este equipo. Con 31/12/2030, el último día completo es el 30.
- **Solo se puede modificar el plan gratuito (`free`).** Es un límite de la CLI.
- **El espacio usado solo se conoce de tu cuenta.** La CLI no lo da de otras personas.

### Lo que hace la CLI y la app no ofrece

| Orden | Motivo |
| --- | --- |
| `account token`, `vault key generate` | Muestran secretos que dan acceso a tu cuenta y que solo usan los programadores. |
| `photos api`, `auth api`, `locker api` | Permiten cualquier petición al servidor sin las comprobaciones de la app. |
| `auth decrypt` y la copia de códigos con `--plaintext` | Dejarían tus claves 2FA sin cifrar en el disco. |
| `photos ml export`, `completion` | Datos y ayudas para programadores. |
| `account request-otp`, `account totp setup` | Son pasos que la ventana de la CLI ya hace sola. |
| `--no-limit` | Cambia la cuota y el vencimiento a la vez. Puedes poner 100 TB y la fecha que quieras por separado. |
| Cambiar el alias de `oracle-ente` | La app lo usa para encontrar tu cuenta. Los demás alias sí se pueden cambiar. |

## Si algo falla

| Mensaje | Qué hacer |
| --- | --- |
| Hace falta iniciar sesión otra vez | Pulsa *Iniciar sesión en la CLI*, o ejecuta la orden que muestra la app en PowerShell. |
| El servidor no aceptó la sesión | Inicia sesión de nuevo. Si sigue igual, la cuenta no está en la lista de administradores del servidor. |
| «No se pudo descargar» en una foto | Pulsa **Ampliar** para reintentar; ahí verás el mensaje original de la CLI. |
| Hay otra tarea usando tus fotos | Espera a que termine la tarea que indica el aviso, o detenla. |
| Copia incompleta | Vuelve a lanzarla: continúa con lo que falte. Los archivos con problemas salen en el mensaje de la CLI. |
| La carpeta ya contiene una copia que esta CLI no reconoce | Si es tuya, marca *Continuar una copia existente* en *Más opciones*. |
| La CLI no confirmó el cambio | Vuelve a consultar para ver cómo ha quedado antes de repetirlo. |
| No hay conexión segura / certificado no válido | Renueva el certificado del servidor. La app no permite saltarse esta comprobación. |
| Comprueba este usuario antes de repetir el cambio | No se pudo confirmar el resultado. Vuelve a abrir el usuario y mira sus valores actuales. |
| Esta versión no tiene las opciones que la app necesita | La CLI cambió. Los cambios quedan desactivados hasta adaptar la app. |

## Configuración

`dist\EnteAdmin.settings.json` guarda el alias de la cuenta y tres direcciones. Se puede editar con el Bloc de notas;
los cambios se aplican al volver a abrir la app. Solo admite direcciones `https://`.
**No escribas ahí contraseñas, claves ni tokens**: la app no los necesita.

La CLI se busca siempre en `%LOCALAPPDATA%\Programs\EnteCLI\ente.exe`.

## Compilar

Necesitas el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0) para Windows x64.
Después, doble clic en `compilar.cmd`: pasa las pruebas y crea `dist\EnteAdmin.exe`.

A mano, desde esta carpeta:

```powershell
dotnet test tests\EnteAdmin.Core.Tests -c Release
dotnet publish src\EnteAdmin.App -c Release -r win-x64 -o dist
```

Para ejecutarla sin publicar: `dotnet run --project src\EnteAdmin.App`.

Si la CLI está instalada, las pruebas comprueban además que acepta los argumentos de cada tarea. Es inofensivo:
usan una carpeta de datos vacía y `--offline`, así que no ven tu sesión ni se conectan a nada.

## Actualizar

- **La app:** ciérrala, cambia el código (y la versión en `Directory.Build.props`) y ejecuta `compilar.cmd`.
  Tu `dist\EnteAdmin.settings.json` se conserva salvo que el de `src\EnteAdmin.App` sea más reciente.
- **.NET:** el `.exe` lleva .NET dentro, así que Windows Update no lo actualiza. Instala el SDK 10 más reciente y vuelve a compilar
  de vez en cuando para incluir sus correcciones de seguridad.
- **La CLI de Ente:** sigue la [guía oficial](https://github.com/ente/ente/blob/main/docs/docs/cli/install.md#update).
  Al abrirse, la app comprueba que la versión nueva conserva las opciones para modificar usuarios. Para comprobar todas las demás,
  ejecuta `compilar.cmd`. Está probada con la 0.4.10.

## Por qué WPF y .NET 10

- Es la tecnología de escritorio de Microsoft para Windows: sin navegador incrustado ni servidor web local.
- .NET pasa cada argumento a `ente.exe` por separado (`ProcessStartInfo.ArgumentList`), sin construir una línea de shell.
- La app no usa ningún paquete de terceros. xUnit solo se usa en las pruebas.
- .NET 10 es una versión con soporte prolongado.

## Seguridad

- La app no guarda credenciales y no escribe archivos de registro. La sesión la gestiona la CLI.
- El correo, el tamaño y la fecha se validan antes de llamar a la CLI. Se rechaza un correo que empiece por `-`, para que no se confunda con una opción.
- Una cuota como `1.500` se rechaza en vez de adivinar si son 1500 o 1,5.
- El inicio de sesión siempre indica tu servidor (`--host`). Sin eso, si el alias no existiera, la CLI enviaría los datos al servidor público de Ente.
- TLS usa la validación normal de Windows. No hay ninguna opción para desactivarla.
- Los textos que escribes llegan a la CLI como un solo dato (`--opción=texto` o detrás de `--`), así que nunca se confunden con otra opción.
- El texto de las notas y los comentarios va por la entrada estándar, para que no aparezca en la lista de procesos de Windows.
- Unas pruebas impiden añadir un cambio que no pida confirmación, o una orden con secretos fuera de la ventana de la CLI.

## Estructura

```
src\EnteAdmin.Core     Lógica: validación, argumentos, lectura de respuestas y pantallas (sin interfaz)
  Tasks\Catalog        Una ficha por tarea: sus datos, su orden y cómo se enseña el resultado
src\EnteAdmin.App      Ventanas WPF
tests\EnteAdmin.Core.Tests   Pruebas, con datos inventados
tests\FakeEnteCli      Programa de mentira para probar el paso de argumentos
dist                   App lista para usar
```

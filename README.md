# SegurNet

![CI](https://github.com/PedroFlores199/SegurNet/actions/workflows/ci.yml/badge.svg)

Aplicación para una aseguradora pequeña: clientes, pólizas de hogar y de coche, recibos, partes de siniestro y peritos. Una API en **ASP.NET Core (.NET 10)** con **SQL Server** y **Entity Framework Core**, y una web en **Blazor** que la usa, con cuatro tipos de usuario.

![Simulador de precio de la web: el desglose se recalcula mientras se rellenan los datos](docs/simulador.jpg)

- **Numeración sin huecos ni repetidos:** `HOG-2026-000001`, `AUT-2026-000001`, `SIN-2026-000001`… aunque varios agentes emitan a la vez. Una prueba emite 20 pólizas a la vez contra SQL Server y comprueba que salen seguidas.
- **Estados con reglas:** una póliza solo pasa de un estado a otro por las flechas permitidas; cualquier otro cambio responde `409 Conflict` con un mensaje claro.
- **Permisos por rol:** un agente solo ve sus clientes, un perito solo sus siniestros y un cliente solo lo suyo (si pide algo ajeno, `403`).
- **Tarea nocturna propia** (`BackgroundService`): recibos impagados, suspensiones, vencimientos y avisos por correo.
- **Probado con una base de datos de verdad:** 65 pruebas de las reglas de negocio y 21 de la API contra SQL Server en Testcontainers, en cada push con GitHub Actions.

## Probarlo

Hace falta Docker. Con un solo comando se arrancan SQL Server, el correo de prueba (Mailpit), la API y la web:

```bash
docker compose up --build
```

| Qué | Dónde |
|---|---|
| Web en Blazor | <http://localhost:5100> |
| Documentación de la API (Scalar) | <http://localhost:8080/docs> |
| Correos enviados (Mailpit) | <http://localhost:8025> |
| Estado de la API | <http://localhost:8080/health> |

Al arrancar por primera vez se crean usuarios, productos y datos de ejemplo de los últimos 12 meses. Todos los usuarios tienen la contraseña `Demo1234!` (en la pantalla de entrada hay un botón para cada uno):

| Rol | Usuario | Qué puede hacer |
|---|---|---|
| Administrador | `admin@segurnet.dev` | Lo ve todo. Usuarios, productos y tarifas, panel de resumen y aprobación de siniestros de más de 3.000 €. |
| Agente | `agente@segurnet.dev` | Sus clientes: alta, simulador de precio, emitir, anular y renovar pólizas, recibos y siniestros. |
| Perito | `perito@segurnet.dev` | Solo los siniestros que tiene asignados: valorarlos o rechazarlos. |
| Cliente | `cliente@segurnet.dev` | Sus pólizas y recibos, abrir un parte y seguir su estado. |

En Scalar, primero `POST /api/auth/login` con uno de esos usuarios y después se pega el token en «Authentication».

### Para desarrollar

Con el SDK de .NET 10:

```bash
docker compose up -d sqlserver mailpit                 # base de datos y correo
dotnet run --project src/SegurNet.Api --launch-profile http   # API en http://localhost:5080/docs
dotnet run --project src/SegurNet.Web                  # web en http://localhost:5100
dotnet test                                            # todas las pruebas (las de la API necesitan Docker)
```

## Cómo está hecho

Una solución con cinco proyectos y las dependencias siempre hacia dentro («arquitectura limpia»):

```mermaid
flowchart LR
    Web[SegurNet.Web<br/>Blazor] -- HTTP + JWT --> Api
    Api[SegurNet.Api<br/>controladores, JWT, OpenAPI] --> Application
    Api --> Infrastructure
    Infrastructure[SegurNet.Infrastructure<br/>EF Core, SQL Server, Identity,<br/>correo, PDF, tarea nocturna] --> Application
    Application[SegurNet.Application<br/>casos de uso, DTO, validación] --> Domain
    Domain[SegurNet.Domain<br/>entidades y reglas del negocio]
```

- **Domain** no conoce a nadie: ni EF Core ni ASP.NET. Las reglas (precio, estados, plazos) están aquí y se prueban sin base de datos.
- **Application** tiene los casos de uso (`ServicioPolizas`, `ServicioSiniestros`…), los DTO y las validaciones con FluentValidation. Habla con la base de datos a través de la interfaz `IAppDbContext`.
- **Infrastructure** implementa esas interfaces: EF Core con SQL Server, ASP.NET Core Identity, la numeración, el correo (MailKit), el PDF (QuestPDF) y la tarea nocturna.
- **Api** son los controladores, la autenticación con JWT, las políticas de autorización, OpenAPI con Scalar y Serilog.
- **Web** es Blazor (modo interactivo en servidor). No toca la base de datos: todo lo pide a la API con el token del usuario.

Así se puede cambiar la base de datos o la web sin tocar las reglas del negocio, y probar esas reglas sin base de datos.

### Estados de la póliza

```mermaid
stateDiagram-v2
    [*] --> Borrador
    Borrador --> Activa: emitir (número y recibos)
    Activa --> Anulada: anular
    Activa --> Suspendida: recibo impagado 30 días
    Suspendida --> Activa: pagar
    Activa --> Vencida: llega la fecha de fin
    Vencida --> [*]: renovar (crea una póliza nueva activa)
```

### Estados del siniestro

```mermaid
stateDiagram-v2
    [*] --> Abierto
    Abierto --> EnPeritaje: asignar perito
    EnPeritaje --> Aprobado: valorar (más de 3.000 €, con aprobación de un administrador)
    EnPeritaje --> Rechazado: rechazar
    Aprobado --> Pagado: pagar
```

## Reglas de negocio

- **Precio de hogar:** prima base + 0,90 € por m² + 0,4 % del valor del contenido; +15 % si la casa es de antes de 1980.
- **Precio de auto:** prima base + 3 % del valor del vehículo; +40 % si el conductor tiene menos de 25 años, −10 % si tiene más de 40; +10 % si el coche tiene más de 10 años.
- **Pago trimestral:** +3 % y 4 recibos. Se redondea a céntimos y la suma de los recibos da exactamente la prima: el céntimo que sobra va al primero.
- **Simulación:** `POST /api/polizas/simular` devuelve el precio y el desglose sin guardar nada.
- **Emitir** crea los recibos; **anular** pasa los pendientes a anulados; **renovar** crea una póliza nueva enlazada, con el precio recalculado y un 5 % de descuento si no hubo siniestros pagados.
- **Siniestros:** solo si la póliza estaba activa el día del suceso y como mucho 30 días después. El importe valorado no puede pasar del valor asegurado, y por encima de 3.000 € lo tiene que aprobar un administrador.
- **Cada noche:** el recibo con 15 días vencido pasa a impagado y a los 30 la póliza se suspende; las pólizas que llegan a su fecha de fin vencen, y 30 días antes se avisa al cliente por correo.
- **Historial:** cada cambio de estado de una póliza o siniestro guarda quién, cuándo, de qué estado a cuál y por qué.

## Decisiones y por qué

- **Numeración con una tabla de contadores, no con una secuencia de SQL Server.** El número se pide con un `MERGE … WITH (UPDLOCK, HOLDLOCK)` dentro de la misma transacción que guarda la póliza. Si otro agente emite a la vez, espera a que termine la primera; y si la emisión falla, la transacción se deshace entera y el número no se pierde. Una `SEQUENCE` no vuelve atrás y dejaría huecos.
- **Concurrencia optimista con `rowversion`.** La póliza y el siniestro llevan una columna `Version`. Al editar un borrador se manda la versión que se leyó; si otra persona guardó entretanto, la API responde `409`. Los cambios de estado simultáneos también chocan: el segundo `UPDATE` no encuentra la versión y salta el `409`.
- **Las reglas viven en las entidades.** `Poliza.Anular()`, `Siniestro.Valorar()`… comprueban el estado y lanzan una excepción de dominio. Un manejador global (`IExceptionHandler`) las convierte en `ProblemDetails` con el código que toca: 400 datos o regla incumplida, 401, 403, 404 y 409 estado no permitido.
- **Sin MediatR ni AutoMapper.** Desde 2025 son de pago para muchas empresas, y sin ellas el código se sigue mejor: cada caso de uso es un método de un servicio y el paso de entidad a DTO está escrito a mano.
- **Listados con `AsNoTracking` y proyección a DTO** (`Select(new …Dto(...))`): SQL Server devuelve solo las columnas necesarias, los totales van en la misma consulta y no hay N+1. La API nunca devuelve entidades de EF.
- **Dinero en `decimal` y fechas en `DateOnly`.** `double` no representa exactamente 0,10 € y los céntimos acabarían descuadrando.
- **El reloj se inyecta (`TimeProvider`).** Las pruebas adelantan días para comprobar impagos y vencimientos sin esperar.
- **Application usa `DbSet` de EF Core** a través de `IAppDbContext`, en lugar de un repositorio por entidad: así los casos de uso pueden escribir consultas LINQ con proyecciones, y siguen sin saber que detrás hay SQL Server.
- **Productos en caché** (`IMemoryCache`), que se vacía cuando el administrador cambia una tarifa. También hay `/health` y un límite de 10 intentos de inicio de sesión por minuto.

## Pruebas

```bash
dotnet test
```

- **`SegurNet.Domain.Tests`** (65 pruebas, sin base de datos): el cálculo del precio con sus casos límite (conductor de 24 y 25 años, 40 y 41, casa de 1979 y 1980, coche de 10 y 11 años, céntimos del trimestral), el DNI y el NIE, y todas las transiciones de estado de la póliza y del siniestro.
- **`SegurNet.Api.Tests`** (21 pruebas): la API entera contra un SQL Server de verdad en **Testcontainers**. DNI mal → 400 con el motivo; un cliente no ve a otro → 403; 20 emisiones a la vez sin números repetidos; anular dos veces → 409; dos ediciones a la vez → 409; un parte de una póliza anulada se rechaza; el perito solo toca lo suyo; y con el reloj adelantado, el recibo pasa a impagado a los 15 días y la póliza se suspende a los 30.

Se usa SQL Server en Docker y no una base de datos en memoria porque lo que hay que probar (transacciones, bloqueos, `rowversion`, índices únicos) solo funciona igual en el motor de verdad.

## Tecnologías

.NET 10 · ASP.NET Core Web API con controladores · Entity Framework Core 10 y migraciones · SQL Server 2022 · ASP.NET Core Identity y JWT · FluentValidation · OpenAPI y Scalar · Blazor · `BackgroundService` · Serilog · QuestPDF · MailKit y Mailpit · xUnit y Testcontainers · Docker Compose · GitHub Actions

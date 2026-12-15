FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src
COPY SegurNet.sln Directory.Build.props* ./
COPY src/SegurNet.Domain/SegurNet.Domain.csproj src/SegurNet.Domain/
COPY src/SegurNet.Application/SegurNet.Application.csproj src/SegurNet.Application/
COPY src/SegurNet.Web/SegurNet.Web.csproj src/SegurNet.Web/
RUN dotnet restore src/SegurNet.Web/SegurNet.Web.csproj
COPY src/ src/
# Sin --no-restore: el paquete con blazor.web.js solo se añade si al restaurar ya están los ficheros .razor.
RUN dotnet publish src/SegurNet.Web/SegurNet.Web.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Europe/Madrid
COPY --from=compilacion /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "SegurNet.Web.dll"]

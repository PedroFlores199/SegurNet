FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src
COPY SegurNet.sln Directory.Build.props* ./
COPY src/SegurNet.Domain/SegurNet.Domain.csproj src/SegurNet.Domain/
COPY src/SegurNet.Application/SegurNet.Application.csproj src/SegurNet.Application/
COPY src/SegurNet.Infrastructure/SegurNet.Infrastructure.csproj src/SegurNet.Infrastructure/
COPY src/SegurNet.Api/SegurNet.Api.csproj src/SegurNet.Api/
RUN dotnet restore src/SegurNet.Api/SegurNet.Api.csproj
COPY src/ src/
RUN dotnet publish src/SegurNet.Api/SegurNet.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    TZ=Europe/Madrid
COPY --from=compilacion /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "SegurNet.Api.dll"]

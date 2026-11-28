# Containerfile compativel com Podman e Docker (podman build -t painel-api .)
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY global.json Painel.sln ./
COPY src/Painel.Core/*.csproj src/Painel.Core/
COPY src/Painel.Infra/*.csproj src/Painel.Infra/
COPY src/Painel.Api/*.csproj src/Painel.Api/
COPY tests/Painel.Core.Tests/*.csproj tests/Painel.Core.Tests/
COPY tests/Painel.Infra.Tests/*.csproj tests/Painel.Infra.Tests/
RUN dotnet restore src/Painel.Api/Painel.Api.csproj
COPY src/ src/
RUN dotnet publish src/Painel.Api/Painel.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 TZ=America/Sao_Paulo
EXPOSE 8080
ENTRYPOINT ["dotnet", "Painel.Api.dll"]

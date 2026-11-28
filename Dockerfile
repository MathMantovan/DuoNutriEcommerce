# Containerfile compativel com Podman e Docker (podman build -t duonutri-api .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json DuoNutri.sln ./
COPY src/DuoNutri.Core/*.csproj src/DuoNutri.Core/
COPY src/DuoNutri.Infra/*.csproj src/DuoNutri.Infra/
COPY src/DuoNutri.Api/*.csproj src/DuoNutri.Api/
COPY tests/DuoNutri.Core.Tests/*.csproj tests/DuoNutri.Core.Tests/
COPY tests/DuoNutri.Infra.Tests/*.csproj tests/DuoNutri.Infra.Tests/
RUN dotnet restore src/DuoNutri.Api/DuoNutri.Api.csproj
COPY src/ src/
RUN dotnet publish src/DuoNutri.Api/DuoNutri.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 TZ=America/Sao_Paulo
EXPOSE 8080
ENTRYPOINT ["dotnet", "DuoNutri.Api.dll"]

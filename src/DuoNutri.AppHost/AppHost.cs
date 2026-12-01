// Ambiente de desenvolvimento local orquestrado pelo Aspire:  aspire run   (na raiz do repositorio)
//
// Ordem de inicializacao (cada etapa so comeca quando a anterior esta saudavel):
//   1. postgres  -> health check nativo do Aspire (aceita conexao e o banco "duonutri" existe)
//   2. api       -> GET /health (responde 200 so depois de migrar, semear e conectar no banco)
//   3. admin     -> GET / no Vite (instala os pacotes npm antes de subir)
//   4. store     -> GET / no Vite (instala os pacotes npm antes de subir)
//
// Producao continua no docker-compose.yml; este projeto e so para desenvolvimento.

var builder = DistributedApplication.CreateBuilder(args);

// Senha do admin local (login do painel). Troque com: dotnet user-secrets set "Parameters:admin-password" "outra" --project src/DuoNutri.AppHost
var adminPassword = builder.AddParameter("admin-password", "admin", secret: true);

// 1) PostgreSQL 16 (mesma versao do compose de producao). A senha e gerada e guardada nos user-secrets do AppHost;
//    o volume mantem os dados entre execucoes (os seeds so rodam com o banco vazio).
var postgres = builder.AddPostgres("postgres")
    .WithImageTag("16-alpine")
    .WithDataVolume("duonutri-aspire-pgdata");

var db = postgres.AddDatabase("duonutri");

// 2) API .NET (Development: gateway de pagamento fake, migrations automaticas). Porta 8080 vem do launchSettings,
//    a mesma do BLING_REDIRECT_URI do .env.example.
var api = builder.AddDotnetProject("api", "../DuoNutri.Api/DuoNutri.Api.csproj")
    .WithReference(db, connectionName: "Default")          // -> ConnectionStrings__Default (vence o valor do .env)
    .WithEnvironment("Admin__Username", "admin")
    .WithEnvironment("Admin__Password", adminPassword)
    .WithEnvironment("SEED_FAKE_DATA", "false")
    .WithEnvironment("SEED_VITRINE", "false")
    .WithHttpHealthCheck("/health")
    .WaitFor(db);

// 3) Admin (Vite). O vite.config.ts encaminha /api para API_URL.
var admin = builder.AddViteApp("admin", "../../web/admin")
    .WithNpm(install: true, installCommand: "ci")
    .WithEndpoint("http", e => e.Port = 5173)
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WithHttpHealthCheck("/")
    .WaitFor(api);

// 4) Loja (Vite).
builder.AddViteApp("store", "../../web/store")
    .WithNpm(install: true, installCommand: "ci")
    .WithEndpoint("http", e => e.Port = 5174)
    .WithEnvironment("API_URL", api.GetEndpoint("http"))
    .WithHttpHealthCheck("/")
    .WaitFor(api)
    .WaitFor(admin);

// O callback OAuth do Bling devolve o navegador para o admin.
api.WithEnvironment("FRONTEND_URL", admin.GetEndpoint("http"));

builder.Build().Run();

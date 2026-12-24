# Stage 1: Build React + TypeScript + Tailwind SPA
FROM node:22-alpine AS frontend-build
WORKDIR /src/frontend

COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci

COPY frontend/ ./
RUN npm run build

# Stage 2: Restore & Publish .NET 10 Web API with bundled SPA, CJK font, and RapidOcrNet Chinese ONNX models
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend-build
WORKDIR /src

COPY src/JiuMiCaseBoard.Api/JiuMiCaseBoard.Api.csproj ./src/JiuMiCaseBoard.Api/
RUN dotnet restore src/JiuMiCaseBoard.Api/JiuMiCaseBoard.Api.csproj

COPY src/JiuMiCaseBoard.Api/ ./src/JiuMiCaseBoard.Api/
COPY --from=frontend-build /src/src/JiuMiCaseBoard.Api/wwwroot ./src/JiuMiCaseBoard.Api/wwwroot

RUN dotnet publish src/JiuMiCaseBoard.Api/JiuMiCaseBoard.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Stage 3: Minimal Offline Runtime Container
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=backend-build /app/publish ./

RUN mkdir -p /app/data /app/evidence /app/exports && \
    chown -R app:app /app/data /app/evidence /app/exports

ENV ASPNETCORE_URLS=http://+:8080 \
    Database__Provider=Sqlite \
    Database__ConnectionString="Data Source=/app/data/caseboard.db" \
    Storage__EvidenceRoot=/app/evidence \
    Storage__ExportsRoot=/app/exports \
    DemoSeed__AutoSeedOnEmpty=true

EXPOSE 8080
VOLUME ["/app/data", "/app/evidence"]

USER app

ENTRYPOINT ["dotnet", "JiuMiCaseBoard.Api.dll"]

FROM node:24-bookworm-slim AS frontend
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS backend
WORKDIR /src/backend
RUN dotnet tool install --global dotnet-ef --version 8.0.11
ENV PATH="${PATH}:/root/.dotnet/tools"
COPY backend/Fiora.csproj ./
RUN dotnet restore Fiora.csproj
COPY backend/ ./
RUN dotnet publish Fiora.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false
# Executável que aplica as migrations no comando de pré-deploy (ou no serviço "migrate" do docker-compose).
RUN dotnet ef migrations bundle --project Fiora.csproj --configuration Release --output /app/efbundle --force

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true
EXPOSE 8080
COPY --from=backend /app/publish/ ./
COPY --from=backend /app/efbundle ./efbundle
COPY --from=frontend /src/frontend/dist/ ./wwwroot/
COPY deploy/docker-entrypoint.sh ./docker-entrypoint.sh
RUN chmod 755 ./docker-entrypoint.sh ./efbundle
# O contêiner inicia como root apenas para preparar o disco persistente;
# o entrypoint troca para o usuário sem privilégios "app" antes de iniciar o servidor.
ENTRYPOINT ["/app/docker-entrypoint.sh"]

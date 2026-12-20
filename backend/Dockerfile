# Imagem única para API e Worker: escolha o projeto com --build-arg PROJECT=CentralPay.Api|CentralPay.Worker
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT=CentralPay.Api
WORKDIR /src
COPY global.json Directory.Build.props CentralPay.sln ./
COPY src/ src/
COPY tests/ tests/
RUN dotnet restore src/${PROJECT}/${PROJECT}.csproj
RUN dotnet publish src/${PROJECT}/${PROJECT}.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG PROJECT=CentralPay.Api
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    APP_DLL=${PROJECT}.dll
WORKDIR /app
# tzdata: datas civis e fuso America/Sao_Paulo (RN-03).
RUN apt-get update && apt-get install -y --no-install-recommends tzdata && rm -rf /var/lib/apt/lists/* \
    && mkdir -p /data && chown -R app:app /data
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_DLL\" \"$@\"", "--"]

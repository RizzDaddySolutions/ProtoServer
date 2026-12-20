# Headless ProtoServer (OPC UA gateway + REST API)
#   docker build -t protoserver .
#   docker run -d --name protoserver -p 4840:4840 -p 127.0.0.1:5080:5080 -v protoserver-data:/data protoserver
#   docker logs protoserver   # the first start prints an admin API key once
#   curl -k https://127.0.0.1:5080/health
#   docker exec protoserver ./protoserver-service keys create ops Operator   # more keys, with a role

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# The web interface (ProtoServer.Web, WebAssembly) needs the WebAssembly build tools.
RUN dotnet workload install wasm-tools
WORKDIR /src
COPY Directory.Build.props ./
COPY ProtoServer.Core/ ProtoServer.Core/
COPY ProtoServer.Sdk/ ProtoServer.Sdk/
COPY ProtoServer.Drivers/ ProtoServer.Drivers/
COPY ProtoServer.Server/ ProtoServer.Server/
COPY ProtoServer.Service/ ProtoServer.Service/
COPY ProtoServer.App/ ProtoServer.App/
COPY ProtoServer.Web/ ProtoServer.Web/
RUN dotnet publish ProtoServer.Service -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .

# Project, API key and certificates live in the volume.
# Inside a container the API must listen on all interfaces, which the service only allows over HTTPS (a plain-HTTP
# non-loopback address is refused at startup). A self-signed certificate is created in /data on the first start; set
# CertificatePath in /data/service.json to use your own.
ENV PROTOSERVER_DATA_DIR=/data \
    PROTOSERVER_API_URLS=https://0.0.0.0:5080
VOLUME /data
# 5080 = REST API and web interface (https://<host>:5080/), 4840 = OPC UA (change the port under OPC UA Server settings to publish another one)
EXPOSE 5080 4840

# The API key is generated on first start. Set PROTOSERVER_API_KEY to choose your own.
ENTRYPOINT ["./protoserver-service"]

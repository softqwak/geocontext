FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /work
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY Directory.Packages.props Directory.Build.props ./
COPY rag/GeoContext.Rag/GeoContext.Rag.csproj rag/GeoContext.Rag/
RUN dotnet restore rag/GeoContext.Rag/GeoContext.Rag.csproj
COPY rag/GeoContext.Rag rag/GeoContext.Rag
COPY src/GeoContext.Application/Documents/PdfText.cs src/GeoContext.Application/Documents/
RUN dotnet publish rag/GeoContext.Rag/GeoContext.Rag.csproj --no-restore -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .
RUN mkdir -p /var/lib/geocontext-rag /originals && chown app /var/lib/geocontext-rag && chmod 700 /var/lib/geocontext-rag
USER app
EXPOSE 8000
ENTRYPOINT ["dotnet", "GeoContext.Rag.dll", "--config", "/etc/geocontext-rag/config.json"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /work
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
COPY Directory.Packages.props Directory.Build.props GeoContext.slnx ./
COPY src/GeoContext.Infrastructure/*.csproj src/GeoContext.Infrastructure/
COPY src/GeoContext.Domain/*.csproj src/GeoContext.Domain/
COPY src/GeoContext.Application/*.csproj src/GeoContext.Application/
RUN dotnet restore src/GeoContext.Infrastructure
COPY src/GeoContext.Web/*.csproj src/GeoContext.Web/
RUN dotnet restore src/GeoContext.Web
COPY src src
COPY rag/GeoContext.Rag/GeoContext.Rag.csproj rag/GeoContext.Rag/
RUN dotnet publish src/GeoContext.Web --no-restore -c Release -o /out
COPY tools/GeoContext.Layers tools/GeoContext.Layers
RUN dotnet publish tools/GeoContext.Layers -c Release -o /layers --use-current-runtime --no-self-contained
FROM build AS tests
COPY rag/GeoContext.Rag rag/GeoContext.Rag
COPY tests tests
RUN dotnet restore GeoContext.slnx
ENTRYPOINT ["dotnet","test","GeoContext.slnx","--no-restore","-c","Release"]
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .
COPY --from=build /layers ./tools/layers
RUN mkdir /data /keys /audit && chown app /data /keys /audit && chmod 700 /data /keys /audit
USER app
ENTRYPOINT ["dotnet","GeoContext.Web.dll"]

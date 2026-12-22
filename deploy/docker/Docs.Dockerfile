FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tools
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_ROLL_FORWARD=Major
RUN dotnet tool install --tool-path /tools docfx --version 2.78.3
FROM tools AS generator
WORKDIR /work
COPY Directory.Build.props Directory.Packages.props ./
COPY src src
RUN dotnet build src/GeoContext.Web
COPY *.md ./
COPY docs docs
COPY deploy/rag/README.md deploy/rag/
COPY rag/openapi.yaml rag/
COPY tests/fixtures/mvp tests/fixtures/mvp
RUN mv docs/docfx.json docs/index.md docs/toc.yml . && /tools/docfx docfx.json --warningsAsErrors && test -s /work/site/index.html && test -s /work/site/api/GeoContext.Viewer.html
FROM caddy:2-alpine
COPY --from=generator /work/site /srv
CMD ["caddy","file-server","--root","/srv","--listen",":8080"]

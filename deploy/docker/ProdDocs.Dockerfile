FROM mcr.microsoft.com/dotnet/sdk:10.0 AS tools
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_ROLL_FORWARD=Major
RUN dotnet tool install --tool-path /tools docfx --version 2.78.3
FROM tools AS generator
WORKDIR /work
COPY docs/prod docs
COPY docs/book docs/book
COPY docs/theme docs/theme
COPY docs/schemas docs/schemas
COPY contracts/service-foundations.openapi.json docs/service-foundations.openapi.json
RUN /tools/docfx docs/docfx.json --warningsAsErrors && test -s /work/docs/_site/index.html && test -s /work/docs/_site/api.html
FROM caddy:2-alpine
COPY --from=generator /work/docs/_site /srv
CMD ["caddy","file-server","--root","/srv","--listen",":8080"]

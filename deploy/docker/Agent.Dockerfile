FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props .
COPY Src Src
RUN dotnet publish Src/CyberCore.API -c Release -o /out && dotnet publish Src/CyberCore.Blazor -c Release -o /ui && cp -r /ui/wwwroot/. /out/wwwroot/
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
RUN mkdir /app/data && chown app /app/data
USER app
ENTRYPOINT ["sh","-ec","export CYBERCORE_AGENT_PASSWORD=$(cat /run/secrets/password); exec dotnet CyberCore.API.dll"]

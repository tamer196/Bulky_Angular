# syntax=docker/dockerfile:1
# Build context is the repository root: docker build -f BulkyWeb/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
WORKDIR /src
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Restore first, from the project files only, so this layer is cached until a package changes.
COPY global.json Directory.Build.props ./
COPY Bulky.Utility/BulkyBook.Utility.csproj Bulky.Utility/
COPY Bulky.Models/BulkyBook.Models.csproj Bulky.Models/
COPY Bulky.DataAccess/BulkyBook.DataAccess.csproj Bulky.DataAccess/
COPY BulkyWeb/BulkyBookWeb.csproj BulkyWeb/
RUN dotnet restore BulkyWeb/BulkyBookWeb.csproj

COPY Bulky.Utility/ Bulky.Utility/
COPY Bulky.Models/ Bulky.Models/
COPY Bulky.DataAccess/ Bulky.DataAccess/
COPY BulkyWeb/ BulkyWeb/
RUN dotnet publish BulkyWeb/BulkyBookWeb.csproj --configuration Release --no-restore --output /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble AS runtime
WORKDIR /app
COPY --from=build /out .

# Port 8080 (not a privileged port), run as the non-root user "app" that the base image provides.
ENV ASPNETCORE_HTTP_PORTS=8080 DOTNET_CLI_TELEMETRY_OPTOUT=1
EXPOSE 8080
# Numeric id of "app", the non-root user of the base image (numeric so that runAsNonRoot checks can verify it).
USER 1654:1654

# The first start applies the migrations before the port opens (minutes on a slow disk), hence the long start period.
# The image has no curl or wget: probe /health/live with bash's /dev/tcp.
HEALTHCHECK --interval=15s --timeout=5s --start-period=300s --retries=5 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health/live HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3 && head -n 1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "BulkyBookWeb.dll"]

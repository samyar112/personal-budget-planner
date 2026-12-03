# syntax=docker/dockerfile:1

# Build context is backend/. Two runnable targets:
#   final   - the API (default)
#   migrate - an EF Core migrations bundle, run once per deploy as the schema owner
# No secret is passed at build time; all configuration arrives as runtime environment variables.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish -c Release -o /app/publish --no-restore

FROM build AS bundle
RUN dotnet tool install --global dotnet-ef --version 10.0.11
ENV PATH="${PATH}:/root/.dotnet/tools"
RUN dotnet ef migrations bundle --configuration Release --output /app/efbundle

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrate
WORKDIR /app
COPY --from=bundle /app/efbundle .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
# The commit this image was built from, read by GET /api/version. Declared last so they do not bust the
# layer cache above. Not secrets: the repository is public. Empty in local builds, which report "dev".
ARG GIT_COMMIT=""
ARG GIT_COMMITTED_AT=""
ENV Build__Commit=$GIT_COMMIT
ENV Build__CommittedAt=$GIT_COMMITTED_AT
# Non-root user shipped in the .NET images (UID 1654).
USER $APP_UID
ENTRYPOINT ["dotnet", "backend.dll"]

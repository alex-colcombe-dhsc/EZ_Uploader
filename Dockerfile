# One image: the .NET API serves the built React app from wwwroot.

# --- Front end -------------------------------------------------------------
FROM node:22-alpine AS web
WORKDIR /web
COPY client/package.json client/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY client/ ./
RUN npm run build

# --- API ---------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Uploader.Api/Uploader.Api.csproj src/Uploader.Api/
RUN dotnet restore src/Uploader.Api/Uploader.Api.csproj
COPY src/ src/
RUN dotnet publish src/Uploader.Api/Uploader.Api.csproj -c Release -o /app --no-restore

# --- Runtime -----------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app ./
COPY --from=web /web/dist ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_gcServer=0
EXPOSE 8080
# Non-root user built into the Microsoft images.
USER $APP_UID
ENTRYPOINT ["dotnet", "Uploader.Api.dll"]

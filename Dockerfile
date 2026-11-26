FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so this layer is cached until the .csproj changes
COPY NuGet.Config .
COPY src/PayLink.Api/PayLink.Api.csproj src/PayLink.Api/
RUN dotnet restore src/PayLink.Api/PayLink.Api.csproj

COPY src/PayLink.Api src/PayLink.Api
RUN dotnet publish src/PayLink.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "PayLink.Api.dll"]

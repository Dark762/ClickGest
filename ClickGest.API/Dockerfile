# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project.
# Copy every project file referenced by the solution before restoring so that
# the modular build works without relying on files copied later.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY global.json Directory.Build.props Directory.Build.targets Directory.Packages.props ./
COPY ["ClickGest.API/ClickGest.API.csproj", "ClickGest.API/"]
COPY ["ClickGest.Infrastructure/ClickGest.Infrastructure.csproj", "ClickGest.Infrastructure/"]
COPY ["ClickGest.Application/ClickGest.Application.csproj", "ClickGest.Application/"]
COPY ["ClickGest.Domain/ClickGest.Domain.csproj", "ClickGest.Domain/"]
COPY ["ClickGest.Shared/ClickGest.Shared.csproj", "ClickGest.Shared/"]
COPY ["ClickGest.ServiceDefaults/ClickGest.ServiceDefaults.csproj", "ClickGest.ServiceDefaults/"]
RUN dotnet restore "./ClickGest.API/ClickGest.API.csproj"
COPY . .
WORKDIR "/src/ClickGest.API"
RUN dotnet build "./ClickGest.API.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./ClickGest.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "ClickGest.API.dll"]

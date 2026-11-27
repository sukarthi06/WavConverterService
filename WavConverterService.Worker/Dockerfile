# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["WavConverterService.Worker/WavConverterService.Worker.csproj", "WavConverterService.Worker/"]
COPY ["WavConverterService.Application/WavConverterService.Application.csproj", "WavConverterService.Application/"]
COPY ["WavConverterService.Infrastructure/WavConverterService.Infrastructure.csproj", "WavConverterService.Infrastructure/"]
COPY ["WavConverterService.Domain/WavConverterService.Domain.csproj", "WavConverterService.Domain/"]
COPY ["WavConverterService.ServiceDefaults/WavConverterService.ServiceDefaults.csproj", "WavConverterService.ServiceDefaults/"]
RUN dotnet restore "./WavConverterService.Worker/WavConverterService.Worker.csproj"
COPY . .
WORKDIR "/src/WavConverterService.Worker"
RUN dotnet build "./WavConverterService.Worker.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./WavConverterService.Worker.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "WavConverterService.Worker.dll"]
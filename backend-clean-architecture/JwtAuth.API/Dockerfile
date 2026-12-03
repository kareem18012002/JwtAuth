FROM mcr.microsoft.com/dotnet/aspnet:10.0-nanoserver-ltsc2022 AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0-nanoserver-ltsc2022 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["JwtAuth.Domain/JwtAuth.Domain.csproj", "JwtAuth.Domain/"]
COPY ["JwtAuth.Application/JwtAuth.Application.csproj", "JwtAuth.Application/"]
COPY ["JwtAuth.Infrastructure/JwtAuth.Infrastructure.csproj", "JwtAuth.Infrastructure/"]
COPY ["JwtAuth.API/JwtAuth.API.csproj", "JwtAuth.API/"]
RUN dotnet restore "./JwtAuth.API/JwtAuth.API.csproj"
COPY . .
WORKDIR "/src/JwtAuth.API"
RUN dotnet build "./JwtAuth.API.csproj" -c %BUILD_CONFIGURATION% -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./JwtAuth.API.csproj" -c %BUILD_CONFIGURATION% -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "JwtAuth.API.dll"]
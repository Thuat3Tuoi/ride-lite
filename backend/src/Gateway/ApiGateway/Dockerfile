# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj and restore dependencies
COPY src/Gateway/ApiGateway/ApiGateway.csproj src/Gateway/ApiGateway/
COPY src/BuildingBlocks/RideLite.Security/RideLite.Security.csproj src/BuildingBlocks/RideLite.Security/
COPY src/BuildingBlocks/RideLite.Messaging/RideLite.Messaging.csproj src/BuildingBlocks/RideLite.Messaging/
COPY src/BuildingBlocks/SharedKernel/SharedKernel.csproj src/BuildingBlocks/SharedKernel/

RUN dotnet restore src/Gateway/ApiGateway/ApiGateway.csproj

# Copy source code and publish
COPY src/BuildingBlocks/RideLite.Security/ src/BuildingBlocks/RideLite.Security/
COPY src/Gateway/ApiGateway/ src/Gateway/ApiGateway/
COPY src/BuildingBlocks/RideLite.Messaging/ src/BuildingBlocks/RideLite.Messaging/
COPY src/BuildingBlocks/SharedKernel/ src/BuildingBlocks/SharedKernel/

RUN dotnet publish src/Gateway/ApiGateway/ApiGateway.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5000
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5000

USER $APP_UID
ENTRYPOINT ["dotnet", "ApiGateway.dll"]


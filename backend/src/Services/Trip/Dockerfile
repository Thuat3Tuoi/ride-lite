# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj files and restore dependencies
COPY src/BuildingBlocks/SharedKernel/SharedKernel.csproj src/BuildingBlocks/SharedKernel/
COPY src/Services/Trip/Trip.Domain/Trip.Domain.csproj src/Services/Trip/Trip.Domain/
COPY src/Services/Trip/Trip.Application/Trip.Application.csproj src/Services/Trip/Trip.Application/
COPY src/Services/Trip/Trip.Infrastructure/Trip.Infrastructure.csproj src/Services/Trip/Trip.Infrastructure/
COPY src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj src/Services/Trip/Trip.Presentation/

COPY src/BuildingBlocks/RideLite.Security/RideLite.Security.csproj src/BuildingBlocks/RideLite.Security/

COPY src/BuildingBlocks/RideLite.Messaging/RideLite.Messaging.csproj src/BuildingBlocks/RideLite.Messaging/

RUN dotnet restore src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj

# Copy source code and publish
COPY src/BuildingBlocks/SharedKernel/ src/BuildingBlocks/SharedKernel/
COPY src/BuildingBlocks/RideLite.Security/ src/BuildingBlocks/RideLite.Security/
COPY src/Services/Trip/ src/Services/Trip/

COPY src/BuildingBlocks/RideLite.Messaging/ src/BuildingBlocks/RideLite.Messaging/

RUN dotnet publish src/Services/Trip/Trip.Presentation/Trip.Presentation.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5001
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5001

USER $APP_UID
ENTRYPOINT ["dotnet", "Trip.Presentation.dll"]


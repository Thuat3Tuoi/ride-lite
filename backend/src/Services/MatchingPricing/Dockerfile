# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj files and restore dependencies
COPY src/BuildingBlocks/SharedKernel/SharedKernel.csproj src/BuildingBlocks/SharedKernel/
COPY src/Services/MatchingPricing/MatchingPricing.Domain/MatchingPricing.Domain.csproj src/Services/MatchingPricing/MatchingPricing.Domain/
COPY src/Services/MatchingPricing/MatchingPricing.Application/MatchingPricing.Application.csproj src/Services/MatchingPricing/MatchingPricing.Application/
COPY src/Services/MatchingPricing/MatchingPricing.Infrastructure/MatchingPricing.Infrastructure.csproj src/Services/MatchingPricing/MatchingPricing.Infrastructure/
COPY src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj src/Services/MatchingPricing/MatchingPricing.Presentation/

COPY src/BuildingBlocks/RideLite.Security/RideLite.Security.csproj src/BuildingBlocks/RideLite.Security/

COPY src/BuildingBlocks/RideLite.Messaging/RideLite.Messaging.csproj src/BuildingBlocks/RideLite.Messaging/

RUN dotnet restore src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj

# Copy source code and publish
COPY src/BuildingBlocks/SharedKernel/ src/BuildingBlocks/SharedKernel/
COPY src/BuildingBlocks/RideLite.Security/ src/BuildingBlocks/RideLite.Security/
COPY src/Services/MatchingPricing/ src/Services/MatchingPricing/

COPY src/BuildingBlocks/RideLite.Messaging/ src/BuildingBlocks/RideLite.Messaging/

RUN dotnet publish src/Services/MatchingPricing/MatchingPricing.Presentation/MatchingPricing.Presentation.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5002
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5002

USER $APP_UID
ENTRYPOINT ["dotnet", "MatchingPricing.Presentation.dll"]


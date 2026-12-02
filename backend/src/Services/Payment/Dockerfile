# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy csproj files and restore dependencies
COPY src/BuildingBlocks/SharedKernel/SharedKernel.csproj src/BuildingBlocks/SharedKernel/
COPY src/Services/Payment/Payment.Domain/Payment.Domain.csproj src/Services/Payment/Payment.Domain/
COPY src/Services/Payment/Payment.Application/Payment.Application.csproj src/Services/Payment/Payment.Application/
COPY src/Services/Payment/Payment.Infrastructure/Payment.Infrastructure.csproj src/Services/Payment/Payment.Infrastructure/
COPY src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj src/Services/Payment/Payment.Presentation/

COPY src/BuildingBlocks/RideLite.Security/RideLite.Security.csproj src/BuildingBlocks/RideLite.Security/

COPY src/BuildingBlocks/RideLite.Messaging/RideLite.Messaging.csproj src/BuildingBlocks/RideLite.Messaging/

RUN dotnet restore src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj

# Copy source code and publish
COPY src/BuildingBlocks/SharedKernel/ src/BuildingBlocks/SharedKernel/
COPY src/BuildingBlocks/RideLite.Security/ src/BuildingBlocks/RideLite.Security/
COPY src/Services/Payment/ src/Services/Payment/

COPY src/BuildingBlocks/RideLite.Messaging/ src/BuildingBlocks/RideLite.Messaging/

RUN dotnet publish src/Services/Payment/Payment.Presentation/Payment.Presentation.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5003
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 5003

USER $APP_UID
ENTRYPOINT ["dotnet", "Payment.Presentation.dll"]


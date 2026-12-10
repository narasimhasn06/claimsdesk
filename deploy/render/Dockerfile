# Hosted demo only: the gateway plus the three services in one container.
# Only the gateway listens on Render's port; the services listen on 127.0.0.1.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ shared/
COPY gateway/ gateway/
COPY services/ services/
RUN dotnet publish gateway/ClaimsDesk.Gateway/ClaimsDesk.Gateway.csproj -c Release -o /app/gateway \
 && dotnet publish services/claims/ClaimsDesk.Claims.Api/ClaimsDesk.Claims.Api.csproj -c Release -o /app/claims \
 && dotnet publish services/documents-ai/ClaimsDesk.Documents.Api/ClaimsDesk.Documents.Api.csproj -c Release -o /app/documents \
 && dotnet publish services/payments/ClaimsDesk.Payments.Api/ClaimsDesk.Payments.Api.csproj -c Release -o /app/payments \
 && dotnet publish services/notifications/ClaimsDesk.Notifications.Api/ClaimsDesk.Notifications.Api.csproj -c Release -o /app/notifications

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
COPY deploy/render/start.sh /app/start.sh
RUN sed -i 's/\r$//' /app/start.sh
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServerMode=0 \
    DOTNET_GCConserveMemory=5
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 && rm -rf /var/lib/apt/lists/*
USER $APP_UID
ENTRYPOINT ["bash", "/app/start.sh"]

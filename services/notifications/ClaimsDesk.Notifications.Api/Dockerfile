FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ClaimsDesk.Shared/ClaimsDesk.Shared.csproj shared/ClaimsDesk.Shared/
COPY services/notifications/ClaimsDesk.Notifications.Api/ClaimsDesk.Notifications.Api.csproj services/notifications/ClaimsDesk.Notifications.Api/
RUN dotnet restore services/notifications/ClaimsDesk.Notifications.Api/ClaimsDesk.Notifications.Api.csproj
COPY shared/ shared/
COPY services/notifications/ services/notifications/
RUN dotnet publish services/notifications/ClaimsDesk.Notifications.Api/ClaimsDesk.Notifications.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ClaimsDesk.Notifications.Api.dll"]
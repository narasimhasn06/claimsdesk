FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ClaimsDesk.Shared/ClaimsDesk.Shared.csproj shared/ClaimsDesk.Shared/
COPY services/payments/ClaimsDesk.Payments.Api/ClaimsDesk.Payments.Api.csproj services/payments/ClaimsDesk.Payments.Api/
RUN dotnet restore services/payments/ClaimsDesk.Payments.Api/ClaimsDesk.Payments.Api.csproj
COPY shared/ shared/
COPY services/payments/ services/payments/
RUN dotnet publish services/payments/ClaimsDesk.Payments.Api/ClaimsDesk.Payments.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ClaimsDesk.Payments.Api.dll"]
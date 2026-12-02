FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ClaimsDesk.Shared/ClaimsDesk.Shared.csproj shared/ClaimsDesk.Shared/
COPY gateway/ClaimsDesk.Gateway/ClaimsDesk.Gateway.csproj gateway/ClaimsDesk.Gateway/
RUN dotnet restore gateway/ClaimsDesk.Gateway/ClaimsDesk.Gateway.csproj
COPY shared/ shared/
COPY gateway/ gateway/
RUN dotnet publish gateway/ClaimsDesk.Gateway/ClaimsDesk.Gateway.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "ClaimsDesk.Gateway.dll"]
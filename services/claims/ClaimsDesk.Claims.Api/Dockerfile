FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ClaimsDesk.Shared/ClaimsDesk.Shared.csproj shared/ClaimsDesk.Shared/
COPY services/claims/ClaimsDesk.Claims.Api/ClaimsDesk.Claims.Api.csproj services/claims/ClaimsDesk.Claims.Api/
RUN dotnet restore services/claims/ClaimsDesk.Claims.Api/ClaimsDesk.Claims.Api.csproj
COPY shared/ shared/
COPY services/claims/ services/claims/
RUN dotnet publish services/claims/ClaimsDesk.Claims.Api/ClaimsDesk.Claims.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 && rm -rf /var/lib/apt/lists/*
USER $APP_UID
ENTRYPOINT ["dotnet", "ClaimsDesk.Claims.Api.dll"]
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY shared/ClaimsDesk.Shared/ClaimsDesk.Shared.csproj shared/ClaimsDesk.Shared/
COPY services/documents-ai/ClaimsDesk.Documents.Api/ClaimsDesk.Documents.Api.csproj services/documents-ai/ClaimsDesk.Documents.Api/
RUN dotnet restore services/documents-ai/ClaimsDesk.Documents.Api/ClaimsDesk.Documents.Api.csproj
COPY shared/ shared/
COPY services/documents-ai/ services/documents-ai/
RUN dotnet publish services/documents-ai/ClaimsDesk.Documents.Api/ClaimsDesk.Documents.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /data/uploads && chown $APP_UID /data/uploads
USER $APP_UID
ENTRYPOINT ["dotnet", "ClaimsDesk.Documents.Api.dll"]
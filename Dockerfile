FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/Kviz.Web/Kviz.Web.csproj src/Kviz.Web/
RUN dotnet restore src/Kviz.Web/Kviz.Web.csproj
COPY src/ src/
RUN dotnet publish src/Kviz.Web -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Kviz.Web.dll"]

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Server/Watch2Gether.Server.csproj Server/
RUN dotnet restore Server/Watch2Gether.Server.csproj
COPY Server/ Server/
COPY Shared/ Shared/
ARG VERSION=0.3.0
RUN dotnet publish Server/Watch2Gether.Server.csproj -c Release --no-restore -p:Version=$VERSION -p:UseAppHost=false -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
COPY LICENSE THIRD-PARTY-NOTICES.txt ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Watch2Gether.Server.dll"]

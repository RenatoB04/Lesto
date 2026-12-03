FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY ["OrchestratorService.csproj", "./"]
RUN dotnet restore "OrchestratorService.csproj" -a $TARGETARCH
COPY . .
RUN dotnet publish "OrchestratorService.csproj" -c Release -o /app/publish --no-restore -a $TARGETARCH

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "OrchestratorService.dll"]
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY src/HomeBudget/HomeBudget.csproj src/HomeBudget/
RUN dotnet restore src/HomeBudget/HomeBudget.csproj
COPY src/HomeBudget/ src/HomeBudget/
ARG BUDGET_VERSION=razvoj
RUN dotnet publish src/HomeBudget/HomeBudget.csproj -c Release --no-restore -o /publish -p:BudgetVersion="$BUDGET_VERSION"

FROM mcr.microsoft.com/dotnet/aspnet:11.0
ARG BUDGET_VERSION=razvoj
LABEL org.opencontainers.image.version="$BUDGET_VERSION"
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Budget__DataPath=/data
RUN install -d -o app -g app /data && touch /data/.keep
COPY --from=build /publish/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "HomeBudget.dll"]

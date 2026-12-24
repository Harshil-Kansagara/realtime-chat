FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.*.props ./
COPY src/RealtimeChat.Domain/*.csproj src/RealtimeChat.Domain/
COPY src/RealtimeChat.Application/*.csproj src/RealtimeChat.Application/
COPY src/RealtimeChat.Infrastructure/*.csproj src/RealtimeChat.Infrastructure/
COPY src/RealtimeChat.Api/*.csproj src/RealtimeChat.Api/
RUN dotnet restore src/RealtimeChat.Api
COPY .editorconfig ./
COPY src src
RUN dotnet publish src/RealtimeChat.Api -c Release --no-restore -o /app

# Chiseled: no shell or package manager, and runs as a non-root user.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "RealtimeChat.Api.dll"]

# Script para iniciar a aplicação BebopIdentity via dotnet run
# Executar este script ao abrir o atalho na Área de Trabalho

param()

# Diretório do projeto
$projectPath = "C:\DEV\BebopIdentity\identityAuthentication\identityAuthentication.csproj"

# Vai para a pasta do projeto (opcional, melhora contexto de logs)
Set-Location -Path (Split-Path -Path $projectPath -Parent)

Write-Host "Iniciando BebopIdentity via 'dotnet run' (projeto: $projectPath)" -ForegroundColor Cyan

# Executa dotnet run no projeto (permanece em execução enquanto o app rodar)
dotnet run --project $projectPath

# Quando o app for finalizado, aguarda tecla para fechar a janela
Write-Host "Aplicação finalizada. Pressione Enter para fechar." -ForegroundColor Yellow
[void][System.Console]::ReadLine()

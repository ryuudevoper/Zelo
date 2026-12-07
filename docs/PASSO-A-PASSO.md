# Passo a passo

## 1. Preparar o PC

1. Instale o **.NET 10 SDK**: <https://dotnet.microsoft.com/download/dotnet/10.0> (Windows x64).
2. Instale o **Git**: <https://git-scm.com/download/win>.
3. Opcional: **GitHub CLI** (`gh`) para criar o repositório pelo terminal: <https://cli.github.com>.

Confira:

```powershell
dotnet --list-sdks
```

Tem que aparecer uma linha começando com `10.`.

## 2. Rodar no seu PC

Na pasta do projeto:

```powershell
dotnet run --project src/Zelo
```

O Windows vai pedir permissão de administrador. Isso é normal.

### Testar só a interface, sem administrador

```powershell
dotnet run --project src/Zelo -p:SemAdmin=true
```

Abre sem o pedido do UAC. Várias funções ficam limitadas (o rodapé avisa), mas dá para mexer nas telas.

## 3. Gerar o executável na mão

Arquivo único, não precisa instalar nada no PC de quem for usar:

```powershell
dotnet publish src/Zelo -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o out/completo
```

Versão leve (precisa do .NET 10 Desktop Runtime no PC de quem for usar):

```powershell
dotnet publish src/Zelo -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out/leve
```

O `.exe` fica em `out/completo/Zelo.exe` ou `out/leve/Zelo.exe`.

## 4. Subir para o GitHub

Crie o repositório (público, para ser código aberto):

```powershell
gh repo create Zelo --public --source . --push
```

Sem o `gh`: crie o repositório vazio pelo site do GitHub e depois:

```powershell
git remote add origin https://github.com/SEU-USUARIO/Zelo.git
```

```powershell
git push -u origin main
```

A cada push, o GitHub Actions compila o projeto (fluxo **Validação contínua**, aba **Actions** do repositório).

## 5. Publicar uma versão (Release)

1. Atualize a versão em `src/Zelo/Zelo.csproj` (`<Version>0.1.0</Version>`), se quiser que o número apareça também quando alguém compilar na mão.
2. Faça o commit.
3. Crie e envie a tag:

```powershell
git tag v0.1.0
```

```powershell
git push origin v0.1.0
```

O GitHub Actions gera e anexa à Release:

- `Zelo-0.1.0-setup.exe` (instalador, feito com Inno Setup a partir de `installer/Zelo.iss`)
- `Zelo-0.1.0-win-x64.exe` (completo)
- `Zelo-0.1.0-win-x64-leve.zip` (precisa do .NET 10)
- `SHA256SUMS.txt`

Para testar os arquivos sem publicar nada: **Actions › build-e-release › Run workflow**. Os arquivos ficam como "artefato" da execução, para baixar.

A atualização automática do app lê a última Release de `ryuudevoper/Zelo` (constante `Updater.Repo`). Com o repositório privado ela responde "nenhuma versão publicada"; passa a funcionar quando o repositório ficar público.

Acompanhe em **Actions**. Quando terminar, a versão aparece em **Releases**, com as notas geradas pelos commits.

Se algo der errado, apague a tag e tente de novo:

```powershell
git tag -d v0.1.0
```

```powershell
git push origin :refs/tags/v0.1.0
```

## 6. Assinatura digital (opcional, recomendado mais para frente)

Sem assinatura, o SmartScreen avisa na primeira vez que alguém abre o `.exe`. Opções:

- **SignPath Foundation**: assinatura gratuita para projetos de código aberto (precisa ser aprovado).
- **Azure Trusted Signing**: pago, barato, aceito pelo SmartScreen.
- Certificado de assinatura de código comprado de uma autoridade (Sectigo, DigiCert etc.).

Com o certificado em mãos, adicione um passo `signtool sign` no workflow antes de criar a Release.

## 7. Onde mexer para adicionar coisas

| Quero adicionar… | Arquivo |
|---|---|
| Uma verificação de saúde | `src/Zelo/Services/Health.cs`: crie um método e coloque na lista `checks` |
| Um ajuste do Windows | `src/Zelo/Services/Tweaks.cs`: um novo item na lista, com valores de registro e o padrão do Windows |
| Uma categoria de limpeza | `src/Zelo/Services/Cleaner.cs`: um novo item em `Categories()` |
| Uma página | `src/Zelo/Pages/` + uma linha no menu em `MainWindow.xaml` e em `MainWindow.xaml.cs` |

Antes de cada commit, compile (`dotnet build src/Zelo -c Release`) e abra as páginas que você mexeu. Todo ajuste novo precisa de explicação, do valor padrão do Windows e de um jeito de desfazer; toda categoria de limpeza só pode apontar para pastas conhecidas.

## 8. Medir FPS, overlay e atalhos

A medição de FPS precisa do Zelo aberto como administrador (no modo limitado, clique em "Modo limitado" no canto de baixo do menu).

1. Abra a página **Jogos e FPS**.
2. Abra o jogo. Para o overlay aparecer por cima, deixe o jogo em **janela** ou **tela cheia sem bordas** (borderless). Em "tela cheia exclusiva" o Windows não deixa nenhuma janela ficar por cima.
3. **Overlay:** ligue o interruptor "Mostrar por cima dos jogos e apps" ou aperte **Ctrl+Alt+O** (padrão). O mesmo atalho desliga.
4. **Gravar partida:** aperte **Ctrl+Alt+R** para começar e de novo para parar. O resumo fica em "Partidas gravadas" e um CSV com cada quadro vai para `Documentos\Zelo\FPS`.
5. **Trocar os atalhos:** em "Atalhos", clique no campo e aperte a combinação nova (por exemplo Ctrl+Shift+F10, ou só F10). Esc cancela; Delete deixa sem atalho. Se outro programa já usa a combinação, o Zelo avisa.
6. **Posição do overlay:** escolha um dos quatro cantos.

### Conferir se a medição está certa

Com o jogo aberto e o contador de FPS dele (ou do Steam, ou do driver) ligado:

- na página, clique em **Testar medição (15 s)** e volte ao jogo; ou
- rode como administrador:

```powershell
Start-Process "C:\caminho\para\Zelo.exe" -ArgumentList "--teste-fps" -Verb RunAs
```

Depois de 15 s abre o relatório `Documentos\Zelo\FPS\teste-fps.txt` com a média, o 1% low, o 0,1% low e os eventos recebidos de cada programa. A "média" do jogo deve bater com o contador dele (diferença de 1 ou 2 FPS é normal, porque cada contador mede num intervalo um pouco diferente).

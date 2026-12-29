<div align="center">

<img src="docs/imagens/zelo.png" width="96" height="96" alt="Logo do Zelo">

<h1>Zelo</h1>

<p><b>Diagnóstico, saúde, limpeza e otimização do PC com Windows, explicando cada passo.</b></p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/actions/workflows/ci.yml"><img alt="Validação contínua" src="https://img.shields.io/github/actions/workflow/status/ryuudevoper/Zelo/ci.yml?branch=main&label=valida%C3%A7%C3%A3o%20cont%C3%ADnua&logo=github&style=flat-square"></a>
<a href="LICENSE"><img alt="Licença MIT" src="https://img.shields.io/badge/licen%C3%A7a-MIT-1f6feb?style=flat-square"></a>
<img alt="Plataforma Windows 10 e 11" src="https://img.shields.io/badge/plataforma-Windows%2010%20%7C%2011-555b66?style=flat-square">
<img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512bd4?logo=dotnet&logoColor=white&style=flat-square">
<img alt="C# 14" src="https://img.shields.io/badge/C%23-14-178600?style=flat-square">
<img alt="WPF" src="https://img.shields.io/badge/interface-WPF-0e7490?style=flat-square">
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><img alt="Última versão" src="https://img.shields.io/github/v/release/ryuudevoper/Zelo?label=vers%C3%A3o&color=d97706&style=flat-square"></a>
</p>

<p>
<a href="https://github.com/ryuudevoper/Zelo/releases/latest"><b>Baixar</b></a>
&nbsp;·&nbsp;
<a href="https://hub.nyxz.vip"><b>Instalar pelo Nyxz Hub</b></a>
&nbsp;·&nbsp;
<a href="https://nyxz.vip/zelo/">Página do Zelo</a>
&nbsp;·&nbsp;
<a href="#compilar">Compilar</a>
&nbsp;·&nbsp;
<a href="docs/PESQUISA.md">Por que cada escolha</a>
</p>

<p><b>Português</b> &nbsp;|&nbsp; <a href="README.en.md">English</a> &nbsp;|&nbsp; <a href="README.es.md">Español</a></p>

<br>
<img src="docs/imagens/zelo-demo.gif" width="860" alt="Animação com a abertura do Zelo e as páginas Visão geral, Segurança, Sensores, Limpeza, Otimizações e Ferramentas">

<p><sub>Se o Zelo te ajudou, deixe uma estrela no repositório: é assim que mais gente encontra o projeto.</sub></p>

</div>

---

O Zelo mostra o que tem dentro do PC, confere a saúde de cada peça, descobre por que ele travou, mede FPS em jogos, atualiza drivers e programas, limpa o que sobra e aplica ajustes que podem ser desfeitos. Cada item diz o que foi visto, por que importa e o que fazer.

Código aberto (MIT), sem conta, sem anúncio e sem coleta de dados. Em português, inglês e espanhol, com ícone ao lado do relógio que mostra as temperaturas.

<table>
<tr>
<td width="50%"><img src="docs/imagens/overview.png" alt="Página Visão geral, com a estrela mostrando o estado do PC"></td>
<td width="50%"><img src="docs/imagens/security.png" alt="Página Segurança e privacidade"></td>
</tr>
<tr>
<td><img src="docs/imagens/sensors.png" alt="Página Sensores"></td>
<td><img src="docs/imagens/tweaks.png" alt="Página Otimizações"></td>
</tr>
<tr>
<td><img src="docs/imagens/tools.png" alt="Página Ferramentas"></td>
<td><img src="docs/imagens/clean.png" alt="Página Limpeza"></td>
</tr>
</table>

## O que ele faz

### Diagnóstico

| Página | O que tem |
|---|---|
| **Visão geral** | Processador, placa-mãe, BIOS, RAM pente por pente, placa de vídeo, monitores, discos, partições e rede. Exporta relatório em HTML. |
| **Saúde** | Discos (SMART, desgaste, temperatura, erros), espaço livre, bateria, antivírus, desligamentos inesperados, telas azuis, erros de hardware (WHEA), temperaturas, RAM sem XMP/EXPO, monitor abaixo da taxa máxima, dispositivos com defeito, TRIM, Windows desatualizado, vida útil do SSD (quanto da escrita prevista já foi usada e quanto falta no mesmo ritmo) e driver de vídeo antigo, com o link oficial do fabricante. |
| **Falhas** | Linha do tempo de 90 dias com telas azuis, desligamentos, erros de hardware, de disco e quedas do driver de vídeo. Lê os arquivos das telas azuis (minidumps) e aponta o driver suspeito, com o código explicado em português. |
| **Sensores** | Temperatura, uso, clock, ventoinhas e consumo em tempo real, com mínimo e máximo. |
| **Histórico** | Temperatura e uso das últimas 24 horas, dos últimos 7 ou 30 dias. Avisa no canto da tela quando o processador ou a placa de vídeo esquentam demais, quando o disco do sistema enche ou quando o Windows marca um disco como em risco. Pode vigiar com o Zelo fechado. |
| **Jogos e FPS** | FPS, média, 1% e 0,1% low e gráfico de tempo de quadro de jogos em DirectX 9 a 12, medidos pelos eventos do Windows (mesmo método do PresentMon), sem injetar nada no jogo. Overlay por cima do jogo, gravação de partidas com atalho e perfis por jogo. |
| **Benchmark** | Processador, memória e disco com histórico, e teste de estabilidade que para sozinho pela temperatura. |
| **Rede** | Ping, variação e perda até o roteador, a internet e um servidor escolhido, com diagnóstico de onde está o problema. Mostra quanto cada programa está baixando e enviando. Compara servidores DNS. |
| **Segurança** | Defender, proteção contra adulteração, firewall, Inicialização Segura, TPM, BitLocker, UAC, integridade de memória, SmartScreen, Área de Trabalho Remota, SMB 1.0 e contas de administrador. Lista quais programas usaram câmera, microfone e localização. |
| **Programas suspeitos** | Tarefas agendadas, serviços, programas da inicialização e abertos e extensões dos navegadores, com o motivo de cada alerta: sem assinatura digital, rodando de pasta temporária, comando escondido, extensão com acesso a todos os sites. Consulta no VirusTotal só pelo código do arquivo, sem enviar o arquivo. |
| **Energia e bateria** | Desgaste, ciclos, autonomia e capacidade ao longo do tempo. O que acordou o PC, quais aparelhos podem acordá-lo (com opção de bloquear e liberar) e o que está impedindo a suspensão. |

### Manutenção e otimização

| Página | O que tem |
|---|---|
| **Drivers** | Versão e data de todos os drivers, dispositivos com problema explicados e atualização pelo Windows Update. |
| **Programas** | Atualizar e instalar pelo winget, lista de instalados com data do último uso e desinstalação. |
| **Limpeza** | Temporários, caches, cache dos navegadores (sem tocar em senha ou histórico), instaladores esquecidos, Windows Update, shaders, Lixeira, sobras de programas, arquivos grandes parados e duplicados. |
| **Espaço em disco** | Mapa em blocos do que ocupa espaço, pasta por pasta, com lista navegável pelo teclado. |
| **Ferramentas** | SFC e DISM com progresso e resultado explicado, cópia e restauração de drivers, testes de tela (pixels mortos), teclado, mouse (taxa real em Hz e botões), som (canal esquerdo e direito) e microfone. Kit de formatação: guarda a lista de programas do winget, os drivers, os ajustes e as preferências numa pasta e reinstala tudo depois de formatar. |
| **Otimizações** | 22 ajustes separados em Seguro, Moderado e Arriscado, cada um com ganho e efeito colateral. Tudo pode ser desfeito. |
| **Inicialização** | O que abre com o Windows e entradas quebradas de programas já removidos. |
| **Ventoinhas** | Curva por temperatura com travas de segurança e volta ao automático ao fechar. |
| **Central de mudanças** | Tudo o que o Zelo alterou e ainda vale (ajustes, inicialização, tarefas, aparelhos que não acordam o PC, agendamentos), com desfazer item por item ou tudo de uma vez. |

## O que ele não faz, de propósito

- **Limpador de registro.** Não deixa o PC mais rápido e pode quebrar programas.
- **"Liberar RAM".** O Windows já usa a memória livre como cache; esvaziar só deixa tudo mais lento depois.
- **Desligar antivírus, firewall, UAC ou Windows Update.** A página Segurança mostra o estado e leva à tela do Windows; quem decide é você.
- **Sites de "atualizador de driver".** Drivers vêm só do Windows Update ou da página do fabricante.
- **Ajustes famosos sem efeito medido**, como NetworkThrottlingIndex ou "turbinar a internet".

## Instalar

**Pelo GitHub**, na página [Releases](https://github.com/ryuudevoper/Zelo/releases/latest):

| Arquivo | Para quem |
|---|---|
| `Zelo-x.y.z-setup.exe` | Instalador com atalho no Iniciar e desinstalação pelo Windows. |
| `Zelo-x.y.z-win-x64.exe` | Um arquivo só, abre direto, sem instalar. |
| `Zelo-x.y.z-win-x64-leve.zip` | Bem menor, mas precisa do [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). |

O `SHA256SUMS.txt` serve para conferir se o arquivo baixado é o mesmo que foi publicado.

**Pelo [Nyxz Hub](https://hub.nyxz.vip)**, um launcher que instala e mantém os programas atualizados. Com o Hub, as atualizações do Zelo chegam por ele.

O Zelo pede permissão de administrador ao abrir. Sem ela o Windows não deixa ler o SMART dos discos, os sensores, as telas azuis e os drivers, nem aplicar ajustes. Recusando, ele abre em modo limitado.

Como o executável ainda não tem assinatura digital, o SmartScreen pode mostrar "O Windows protegeu o computador". Clique em "Mais informações" e em "Executar assim mesmo", ou compile você mesmo.

## Segurança e privacidade

- Antes de mexer no sistema, o Zelo oferece criar um ponto de restauração do Windows. A caixa vem desmarcada e explicada; quem decide é você.
- O valor original de cada ajuste fica guardado, e "Desfazer" devolve exatamente o que estava lá.
- Sobras de programas e arquivos pessoais vão para a Lixeira. Só cache e temporário são apagados direto.
- Toda ação que muda algo fica registrada em `%LOCALAPPDATA%\Zelo\zelo.log`.
- O Zelo só se conecta quando você pede: Windows Update, winget, teste de rede, procura de versão nova no GitHub e envio de feedback.
- O feedback só sai quando você clica em Enviar, depois de marcar o consentimento. Vai o que você escreveu e anexou, mais a versão do Zelo e do Windows. Nenhum token fica dentro do app: quem entrega a mensagem é o servidor do projeto.
- O histórico de temperaturas fica só no PC e é apagado depois de 30 dias.

## Temperatura do processador

Para ler temperatura e clock da CPU, o Windows precisa de um driver de acesso ao hardware. O Zelo usa o [PawnIO](https://github.com/namazso/PawnIO), assinado e de código aberto, que substituiu o antigo WinRing0. Ele não vem junto: a página Sensores oferece instalar pelo winget. Alguns anticheats recusam esse tipo de driver; se acontecer, desinstale em Configurações > Aplicativos.

## Linha de comando

```powershell
Zelo.exe --saude --json | Out-Host
```

| Comando | O que faz |
|---|---|
| `--saude [--json]` | Verificação de saúde. Código de saída 0 (ok), 1 (atenção) ou 2 (crítico). |
| `--seguranca [--json]` | Estado das proteções do Windows. |
| `--falhas [--json]` | Telas azuis, desligamentos e erros de hardware dos últimos 90 dias. |
| `--limpar-seguro` | Limpeza só das categorias marcadas como Seguro. |
| `--relatorio [arquivo]` | Relatório HTML do PC. |
| `--backup-drivers [pasta]` | Cópia dos drivers de terceiros. |

## Compilar

Precisa do [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) no Windows 10 ou 11 de 64 bits.

```powershell
git clone https://github.com/ryuudevoper/Zelo.git
cd Zelo
dotnet run --project src/Zelo
```

Para gerar os arquivos de distribuição e publicar uma versão, veja [docs/PASSO-A-PASSO.md](docs/PASSO-A-PASSO.md).

```
src/Zelo/
  Core/       utilidades: registro de ações, formatação, chamadas ao Windows
  Services/   a lógica de cada função (saúde, falhas, sensores, limpeza, ajustes...)
  Controls/   gráficos e componentes visuais
  Pages/      as telas, que só chamam os serviços
installer/    script do instalador (Inno Setup)
```

## Contribuir

Bugs e sugestões são bem-vindos pela página **Enviar feedback** dentro do app ou pelas [issues](https://github.com/ryuudevoper/Zelo/issues). Antes de abrir um pull request, leia o [CONTRIBUTING.md](CONTRIBUTING.md). Para falhas de segurança, siga o [SECURITY.md](SECURITY.md).

## Créditos

- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0): leitura de sensores.
- [PawnIO](https://github.com/namazso/PawnIO): driver opcional para sensores da CPU.
- [winget](https://github.com/microsoft/winget-cli): instalação e atualização de programas.
- [TraceEvent](https://github.com/microsoft/perfview) (MIT): eventos do Windows para medir FPS e uso de rede.
- Ideias de projetos como [ResetExplode](https://github.com/GustavoReset/ResetExplode), [BlueScreenView](https://www.nirsoft.net/utils/blue_screen_view.html), [WizTree](https://diskanalyzer.com), [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller), [BleachBit](https://github.com/bleachbit/bleachbit) e [WinUtil](https://github.com/ChrisTitusTech/winutil). Nenhum código deles foi copiado.

## Assinatura de código

Assinatura gratuita fornecida por [SignPath.io](https://about.signpath.io), certificado da [SignPath Foundation](https://signpath.org). Só são assinados arquivos compilados pelo GitHub Actions a partir deste repositório, com aprovação do mantenedor. O Zelo não transfere informações para outros sistemas da rede, a não ser quando a pessoa pede. Detalhes em [docs/ASSINATURA.md](docs/ASSINATURA.md).

## Licença

MIT. Veja [LICENSE](LICENSE). Criado por RyuuDev, distribuído por [Nyxz](https://nyxz.vip).

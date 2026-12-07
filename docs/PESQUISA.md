# Pesquisa e decisões

Resumo do que foi olhado antes de escrever o Zelo, do que foi aproveitado como ideia e do que ficou de fora.

## Projetos parecidos

| Projeto | O que tem de bom | O que o Zelo fez diferente |
|---|---|---|
| ResetExplode (C#/WPF, MIT) | Sensores com LibreHardwareMonitor, ajustes com cópia do valor original, benchmarks, instalador via winget | Mesma base técnica. O Zelo foca em saúde explicada, sobras de programas e arquivos esquecidos, e separa os ajustes por risco. |
| Bulk Crap Uninstaller (C#, Apache-2.0) | Melhor detecção de sobras do mercado, guarda o registro antes de remover | Ideia de comparar pastas com nome, fabricante e pasta de instalação. O Zelo é mais conservador: na dúvida, não mostra. |
| BleachBit (Python, GPL) | Limpeza por categorias com descrição | Mesma ideia de categoria + explicação. |
| WinUtil (PowerShell, MIT) | Ajustes do Windows com "desfazer" | Ideia de cada ajuste ter o caminho de volta. |
| CrystalDiskInfo | Referência de SMART | O Zelo usa o contador de confiabilidade do próprio Windows (`MSFT_StorageReliabilityCounter`) e o SMART lido pela LibreHardwareMonitor. |
| FanControl, OpenRGB, LibreHardwareMonitor | Sensores e controle | Usado como biblioteca (LibreHardwareMonitorLib). |

## Decisões técnicas

- **C# com WPF no .NET 10.** É o caminho com menos atrito no Windows: WMI, registro, Windows Update e a LibreHardwareMonitorLib são todos nativos de .NET. O .NET 8 saiu de suporte em novembro de 2026; o 10 é LTS até novembro de 2028.
- **Rust foi considerado.** A interface ficaria mais leve, mas sensores, WMI e Windows Update exigiriam muita ponte com COM e com uma biblioteca em C#. Para a primeira versão o ganho não pagava o custo.
- **Sensores só atualizam com a página visível**, para o app não gastar CPU parado.
- **PawnIO em vez de WinRing0.** O WinRing0 tem falha conhecida e é bloqueado pelo Defender. A LibreHardwareMonitor trocou para PawnIO em 2025. O PawnIO não vem embutido; o usuário escolhe instalar, com o aviso sobre anticheats.
- **winget para programas.** É o gerenciador oficial, baixa direto do fabricante e confere o hash. O winget não tem saída em JSON para `upgrade` e `search`, então a tabela de texto é lida pela posição das colunas do cabeçalho, o que funciona em qualquer idioma.
- **Windows Update para drivers** (API oficial `Microsoft.Update.Session`). Sites de "atualizador de driver" são fonte comum de malware e de driver errado.
- **Último uso de programas pelo Prefetch.** O Windows não guarda "último uso" de forma confiável na lista de programas; a pasta Prefetch registra cada `.exe` executado.

## Sobras de programas: como evita falso positivo

Uma pasta só aparece se **tudo** isto for verdade:

1. Fica em Arquivos de Programas, ProgramData, AppData (Local, Roaming, LocalLow) ou `AppData\Local\Programs`.
2. O nome não bate com nenhum programa instalado (nome, fabricante, pasta de instalação), nenhum app da Microsoft Store, nem nenhum atalho do menu Iniciar.
3. Não está numa lista de pastas do sistema e de ferramentas conhecidas.
4. Nenhum programa aberto, serviço ou item de inicialização usa algo dentro dela.
5. Nenhum arquivo dentro dela mudou nos últimos 90 dias.

Se dentro houver pastas com nome de save, mundo, perfil, captura ou backup, a certeza vira "Baixa" e aparece um aviso. Tudo vai para a Lixeira.

## O que ficou de fora e por quê

- **Limpador de registro.** Malwarebytes, How-To Geek e a própria Microsoft concordam: não melhora desempenho e pode quebrar programas.
- **"Otimizar RAM" / esvaziar memória.** A RAM "livre" vira cache; esvaziar só obriga o Windows a ler tudo de novo do disco.
- **Desfragmentar SSD.** O Windows já faz TRIM; desfragmentar só gasta vida útil.
- **Ajustes de rede famosos** (`NetworkThrottlingIndex`, `SystemResponsiveness`, `TcpAckFrequency`). Não há medição consistente de ganho nas versões atuais do Windows.
- **Desligar Defender, firewall, UAC, Windows Update.** Risco alto demais para um app de manutenção. O Defender com Proteção contra Adulteração ignora a maioria dessas mudanças de qualquer jeito.

## Próximos passos

Em ordem de valor para quem usa:

1. **Controle de ventoinhas** com curva por temperatura (a LibreHardwareMonitorLib já expõe os controles; falta interface e limites de segurança, como nunca deixar abaixo de 20% com a CPU acima de 70 °C).
2. **Histórico de temperatura** em gráfico e alerta na bandeja quando passar do limite.
3. **Benchmark de placa de vídeo** com um shader simples em Direct3D 11 (Vortice.Windows).
4. **Teste de estresse** de CPU e RAM com corte automático por temperatura.
5. **Tarefas agendadas** na página Inicialização (muitos programas se escondem lá).
6. **Duplicados**: arquivos iguais em pastas diferentes (comparando tamanho e depois hash).
7. **Agendamento de limpeza** semanal, só com categorias seguras.
8. **Instalador** (MSIX ou Inno Setup) e assinatura digital, para o SmartScreen não avisar.
9. **Tradução** para inglês e espanhol, com os textos tirados do código.
10. **Interface em linha de comando** (`zelo saude --json`) para uso em scripts.

## Fontes

- LibreHardwareMonitor: troca de WinRing0 por PawnIO (changelog, PR #1857).
- Documentação do Windows Update Agent API (Microsoft Learn): `IUpdateSearcher::Search`, critério `Type='Driver'`.
- Malwarebytes, "Registry cleaners: digital snake oil".
- How-To Geek, "Why using a registry cleaner won't speed up your PC".
- Microsoft: ciclo de vida do Windows 10 (fim do suporte em 14/10/2025) e do Windows 11 por versão.
- Teste do Bulk Crap Uninstaller na TweakTown.

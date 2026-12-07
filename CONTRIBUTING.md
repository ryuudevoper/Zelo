# Contribuir com o Zelo

Obrigado pelo interesse. O Zelo segue algumas regras que valem para qualquer mudança.

## Princípios

- **Nada muda no PC sem a pessoa pedir.** Verificações só leem. Ações que alteram algo pedem confirmação, ficam no registro (`Log.Write`) e, quando possível, podem ser desfeitas.
- **Explique em português simples.** Cada item diz o que foi visto, por que importa e o que fazer. Sem jargão desnecessário, sem exagero e sem promessa de ganho que não foi medido.
- **Sem dado saindo do PC.** Conexões só acontecem por ação da pessoa (Windows Update, winget, teste de rede, procura de versão e feedback).
- **Ajustes com efeito comprovado.** Ajuste novo precisa de fonte ou medição, do valor padrão do Windows e de um jeito de desfazer. Ajustes "famosos" sem efeito medido ficam de fora (veja `docs/PESQUISA.md`).
- **Interface sóbria.** Animações curtas (abaixo de 300 ms), respeitando a opção de animações do Windows. Nada depende só de cor: todo nível tem palavra e ícone.

## Como enviar uma mudança

1. Abra uma issue antes de mudanças grandes, para combinar a ideia.
2. Crie um branch a partir da `main`.
3. Compile em Release (`dotnet build src/Zelo -c Release`) e abra as páginas que você mexeu. Para testar a interface sem o aviso de administrador: `dotnet run --project src/Zelo -p:SemAdmin=true`.
4. Abra o pull request explicando o que muda e como você conferiu.

## Onde fica cada coisa

| Para adicionar | Onde |
|---|---|
| Verificação de saúde | `src/Zelo/Services/Health.cs` |
| Item de segurança | `src/Zelo/Services/Security.cs` |
| Ajuste do Windows | `src/Zelo/Services/Tweaks.cs` |
| Categoria de limpeza | `src/Zelo/Services/Cleaner.cs` |
| Página | `src/Zelo/Pages/` e uma linha no menu em `MainWindow.xaml` e `MainWindow.xaml.cs` |

Ao contribuir, você concorda que o seu código seja distribuído sob a licença MIT do projeto.

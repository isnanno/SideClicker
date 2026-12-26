# SideClicker

Auto clicker simples para Windows que liga e desliga pelo **botão lateral do mouse**.

![SideClicker](screenshot.png)

## Como usar

1. Baixe o `SideClicker.exe` em [Releases](../../releases/latest) e abra. Não precisa instalar.
2. Escolha o intervalo entre os cliques, em milissegundos.
3. Aperte o botão lateral do mouse para começar e aperte de novo para parar.

Em **Opções** dá para trocar a hotkey (outra lateral, botão do meio ou uma tecla), escolher o botão do clique e manter a janela sempre visível.

## Bom saber

- Enquanto o programa está aberto, a hotkey perde a função normal (a lateral não volta página, por exemplo).
- Ele não clica quando o cursor está sobre a própria janela.
- Para clicar em um programa aberto como administrador, abra o SideClicker como administrador também.
- O `.exe` não é assinado, então o Windows pode mostrar um aviso. O programa monitora mouse e teclado só para detectar a hotkey; não grava nem envia nada.
- As configurações ficam em `SideClicker.ini`, ao lado do `.exe`.

## Compilar

Rode `build.cmd`. Ele usa o compilador C# que já vem no Windows (.NET Framework 4).

## Licença

[MIT](LICENSE)

# HV USB Manager

<p align="center">
  <a href="https://github.com/mcnick501/HVUsbManager/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/mcnick501/HVUsbManager?label=Download&style=for-the-badge&color=2563eb"></a>
  <a href="https://ko-fi.com/nikolaosmakrygennis"><img alt="Buy me a coffee" src="https://img.shields.io/badge/Buy%20me%20a%20coffee-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge"></a>
</p>

Entregue dispositivos USB de um host Windows com Hyper-V às suas máquinas virtuais — a partir de uma janela simples.

## ⚠️ Use por sua conta e risco

O programa faz alterações reais no host: coloca discos USB offline e atribui-os a VMs, partilha dispositivos USB pela rede (TCP 3240), altera regras de firewall e cria tarefas agendadas que correm como SYSTEM.

- Faça backup dos dados dos discos que atribuir.
- Experimente primeiro num host ou VM não crítico.

O software é fornecido «tal como está», sem qualquer garantia. O autor não se responsabiliza por perda de dados, indisponibilidade ou outros danos resultantes da sua utilização. Consulte [LICENSE](LICENSE).

## O que faz

- **Discos e pen drives USB → passthrough.** O disco é colocado offline no host e adicionado à VM como disco SCSI. Funciona com qualquer convidado (Windows, Linux, Home Assistant OS) sem software dentro da VM. A VM pode estar em execução.
- **Qualquer outro dispositivo USB → USB/IP.** Dongles de licença, pen drives Zigbee/Z-Wave, adaptadores seriais etc. são compartilhados pela rede com o [usbipd-win](https://github.com/dorssel/usbipd-win). O programa mostra comandos prontos para copiar na VM.
- **Atribuições permanentes.** Os discos são reconhecidos pelo número de série e voltam para a mesma VM após reinicialização, queda de energia ou quando são reconectados — mesmo que a numeração mude.
- **Funciona em segundo plano.** Início opcional com o Windows na bandeja, atualização automática ao conectar ou desconectar USB.
- **12 idiomas** + suas próprias traduções.

## Requisitos

- Windows Server 2016 / 2019 / 2022 / 2025, ou Windows 10/11 Pro/Enterprise com Hyper-V e as ferramentas de gerenciamento do Hyper-V.
- .NET Framework 4.5 ou mais recente (já incluído no Windows).
- Privilégios de Administrador (o programa os solicita sozinho).
- Somente para USB/IP: usbipd-win no host (o programa pode instalá-lo) e um cliente USB/IP dentro da VM.

## Instalação

1. Descompacte e execute `HVUsbManager.exe`.
2. Na primeira vez o Windows pode bloqueá-lo: botão direito → Propriedades → **Desbloquear**, ou SmartScreen → *Mais informações* → *Executar assim mesmo*.
3. Ao ativar uma opção de inicialização, o programa oferece copiar-se para `C:\Program Files\HVUsbManager\` — responda **Sim** (recomendado por segurança).

## Discos USB (passthrough)

1. Abra **Discos USB** e selecione o disco.
2. Escolha a VM e clique em **Conectar à VM**.
3. Para devolvê-lo ao host, clique em **Desconectar da VM**. Ejete-o antes dentro da VM.

Sempre desconecte pelo programa — se removê-lo no Gerenciador do Hyper-V, ele será conectado de novo automaticamente. Um disco desconectado aparece como **Ausente**; um conectado mas fora da sua VM aparece como **Pendente**, com o botão **Reconectar**.

## Outros dispositivos USB (USB/IP)

1. Abra **Dispositivos USB/IP**. Se o usbipd-win não estiver instalado, clique em **Instalar usbipd-win**.
2. Selecione o dispositivo e clique em **Share**. (**Force** só para dispositivos retidos pelo host, ex.: teclados.)
3. Em **Conexão a partir da VM**, escolha a VM e o convidado Windows ou Linux, clique em **Copiar comandos** e execute-os na VM.
4. **Firewall só para esta VM** abre a TCP 3240 apenas para o IP dessa VM.

**Ligação automática:** selecione o dispositivo e a VM e clique em **Ligação automática a [VM]**. Numa VM Windows pede as credenciais de administrador da VM (não são guardadas), instala o usbip-win2 na VM se faltar (via PowerShell Direct), liga o dispositivo e configura-o para voltar a ligar em cada arranque. Numa VM Linux abre uma janela SSH que faz o mesmo.

O Share permanece após reiniciar o host. O BusId é a porta USB física — se mudar o dispositivo de porta, compartilhe de novo.

## Configurações

- **Idioma** — automático ou um dos 12; **Exportar modelo de tradução** para um novo.
- **Iniciar com o Windows** — abre oculto na bandeja ao fazer login, sem prompt do UAC.
- **Fechar para a bandeja** — o X oculta a janela; saia pelo ícone da bandeja.
- **Restaurar após reinicialização ou queda de energia** — tarefa como SYSTEM 1 minuto após a inicialização, mesmo sem login.
- **Reconectar automaticamente** — quando um disco salvo é reconectado.
- **Iniciar VMs que ficaram desligadas** — após a restauração, inicia VMs com Automatic Start Action que não iniciaram por falta do disco.

## Arquivos e linha de comando

| | |
|---|---|
| Configurações e atribuições salvas | `C:\ProgramData\HVUsbManager\config.json` |
| Log da restauração na inicialização | `C:\ProgramData\HVUsbManager\restore.log` |
| Idiomas adicionais | `C:\ProgramData\HVUsbManager\lang\<code>.json` |
| Tarefas agendadas | Agendador de Tarefas → `HVUsbManager` |

- `HVUsbManager.exe --restore` — restaurar as atribuições sem janela.
- `HVUsbManager.exe --tray` — iniciar oculto na bandeja.
- `HVUsbManager.exe --lang=pt` — abrir em um idioma específico.
- `HVUsbManager.exe --demo` — testar a interface com dados de exemplo; nada é alterado.

## Bom saber

- O host e a VM não podem usar um disco passthrough ao mesmo tempo.
- O Home Assistant OS não tem cliente USB/IP; para Zigbee/Z-Wave um coordenador de rede costuma ser mais confiável.
- Se algo der errado após uma reinicialização, verifique primeiro o `restore.log`.
- As pens USB normais são geralmente *suportes amovíveis* e o Windows não permite passthrough para elas. O programa marca-as como **Amovível** e envia-o para o USB/IP. Discos rígidos e SSD USB externos normalmente funcionam com passthrough.

## Apoio ☕

O HV USB Manager é gratuito. Se lhe poupou tempo, pode [pagar-me um café](https://ko-fi.com/nikolaosmakrygennis). Erros e ideias em [Issues](../../issues).

---
MIT + Commons Clause · © 2026 Nikolaos Makrygennis  
Utilização gratuita, também no trabalho, mas não é permitido vendê-lo. Consulte [LICENSE](LICENSE).

[English](../../README.md) · [Русский](../../README.ru.md) · [Deutsch](README.de.md) · [Español](README.es.md) · [Français](README.fr.md) · **Português (BR)** · [Українська](README.uk.md) · [简体中文](README.zh-CN.md) · [日本語](README.ja.md) · [한국어](README.ko.md)

# VoxLane

Use seu celular Android como microfone no Windows e ouça o som do PC nos fones conectados ao celular. Você pode falar e ouvir ao mesmo tempo pela rede local. Todos os recursos são gratuitos, sem cadastro nem assinatura.

Os aplicativos para Windows e Android e o site usam o idioma do sistema. Também é possível escolher português do Brasil, inglês, russo, ucraniano, alemão, francês, espanhol, japonês, coreano ou chinês simplificado.

[Site](https://coverushka.github.io/VoxLane/?lang=pt-BR) · [Versão mais recente](https://github.com/CovERUshKA/VoxLane/releases/latest) · [API pública](../../SDK/README.md) · [Guia de compilação](../Build.md)

<img src="../../docs/assets/screens/pt-BR/windows.png" width="72%" alt="Controles do microfone e transmissão de áudio estéreo para o celular no VoxLane para Windows"> <img src="../../docs/assets/screens/pt-BR/android.png" width="23%" alt="Conexão e seleção de microfone no VoxLane para Android">

**Aparência.** Escolha o tema no topo do aplicativo ou do site. O monitor segue o sistema, o sol ativa o tema claro e a lua ativa o escuro. Cada aplicativo e o navegador salvam suas próprias escolhas. No Android, toque no ícone do tema no topo ou procure a opção perto das atualizações.

## Downloads

| Dispositivo | Escolha uma opção |
| --- | --- |
| Windows 10 ou 11 x64 | [Instalador (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) ou [Versão portátil (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe). As duas opções incluem o .NET, o instalador do Android e o efeito de áudio do microfone. |
| Android 8 ou mais recente | [Baixar APK](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| Desenvolvedores | [SharedMic SDK e exemplos](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Instalação no Windows.** Execute `VoxLane-Setup.exe`, escolha a pasta de instalação e siga as instruções do assistente. Para usar a versão portátil, abra `VoxLane.exe` diretamente.

Os arquivos para Windows não têm assinatura digital. No PowerShell, compare o SHA-256 gerado por `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` com as [somas de verificação da versão](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt). Se você instalou o VoxLane por meio de um MSI, atualize-o pelo próprio aplicativo. As versões de teste geradas pela integração contínua usam uma chave temporária de assinatura do Android.

## Atualizações a partir da versão 1.1

Se você usa a versão 1.0, baixe a versão mais recente para Windows e Android na [página de versões](https://github.com/CovERUshKA/VoxLane/releases/latest) e instale os dois aplicativos manualmente.

Depois disso, cada aplicativo busca atualizações 15 segundos após abrir e a cada 6 horas enquanto estiver aberto. No PC, clique em **Atualizar**. No Android, toque no número da versão abaixo de **VoxLane**. Nessa tela você pode desativar a busca automática, verificar se há atualizações e iniciar o download. Desconecte o celular do PC antes de instalar e confirme a instalação em cada dispositivo.

## Primeira conexão

1. Abra o VoxLane no PC e conecte o celular à mesma rede de confiança. O PC pode usar uma conexão por cabo Ethernet. Se o Firewall do Windows pedir permissão, permita o acesso na rede privada.
2. **Escolha a entrada de voz do jogo.** Em **Microfone no jogo**, selecione a opção **APO** do microfone com o MixDeckMic v2. Para configurar o efeito, abra **Ajustes do APO → Escolher microfone e gerenciar APO**. Selecione o mesmo dispositivo de gravação no jogo. Se você já tem o VB-CABLE e quer transmitir apenas o áudio do celular, selecione **CABLE Output** no VoxLane e no jogo.
3. Conecte os fones ao celular. Para ouvir em estéreo, selecione **Celular** em **Microfone**. Se quiser receber o som do PC, ative **Áudio do Windows** no Android antes de se conectar.
4. No aplicativo para Android, toque em **Ler código QR**. Escaneie o código da [tela de pareamento](../../docs/assets/screens/pt-BR/pairing.png) do seu PC, toque em **Conectar** e permita o acesso ao microfone. Use o código que aparece no seu próprio PC. As capturas de tela mostram apenas exemplos.
5. Em **Áudio do Windows** no PC, escolha a saída usada pelo jogo e ative a transmissão. Tudo o que tocar nessa saída, inclusive as notificações, também será enviado ao celular. O dispositivo de saída original continua reproduzindo o som.

Use fones de ouvido para evitar microfonia entre os alto-falantes do PC e o microfone do celular.

No Android 12 ou superior, escolha **Celular** ou **Bluetooth** antes ou durante a sessão. Permita o acesso a dispositivos próximos e ative as chamadas nos fones. Se eles desconectarem, o VoxLane usa o microfone e o alto-falante do celular sem perder a conexão com o PC. O microfone silenciado continua silenciado. Ao reconectar os fones, o Bluetooth volta se você não tiver escolhido Celular. Para estéreo, use o microfone do celular.

## Conexão com um toque no Android (opcional, 1.3.0)

1. Com o celular desconectado, abra as **Configurações** do VoxLane no Windows. Ative **Iniciar ao entrar no Windows** e **Minimizar para a bandeja do sistema**. Em **Conexão rápida**, selecione **Criar QR code** para gerar um código separado.
2. No VoxLane para Android, toque em **Ler código QR**, escaneie esse código e selecione **Lembrar PC**. Para usar os Galaxy Buds, escolha no PC a saída de áudio do jogo, ative **Enviar áudio do Windows** nas configurações do VoxLane para o celular salvo e ligue **Áudio do Windows** no Android.
3. Toque em **Conectar**, conceda as permissões e desconecte-se. Toque em **Adicionar às configurações rápidas** (Android 13+) ou edite o painel de configurações rápidas para adicionar o VoxLane. Toque no atalho para se conectar e desbloqueie o celular se necessário. Toque novamente para se desconectar.

Não compartilhe o código. Se o IP do PC mudar, escaneie novamente o código nas configurações do PC. Para cancelar o acesso, selecione **Revogar acesso** nesse mesmo local. Para fechar o aplicativo, clique com o botão direito no ícone da bandeja e escolha **Sair**.

## Como usar com o MixDeck

Você pode instalar o VoxLane e o [MixDeck 1.3 ou mais recente](https://github.com/CovERUshKA/MixDeck/releases/latest) separadamente. Feche as versões antigas do MixDeck que só aceitam um cliente por vez. Se o efeito v2 já estiver configurado, mantenha-o ativo. Abra os dois aplicativos com a mesma conta do Windows e o mesmo nível de permissão, de preferência sem privilégios de administrador.

No MixDeck, ative **Enviar ao microfone** e **Atenuação automática**. O detector analisa a voz do celular depois dos ajustes de ganho e **Corte de ruído** do VoxLane, antes do controle **Voz durante a reprodução** do MixDeck. Ajuste **Redução da música** e **Limiar de voz** no MixDeck. Quando o celular está em silêncio, o efeito ainda pode reagir ao microfone original. O volume da música que você ouve no PC tem um controle separado.

**O que fica em silêncio.** `Ctrl+Alt+M` silencia ou reativa apenas a voz do celular. As outras fontes podem continuar audíveis. Mesmo que você desmarque **Incluir microfone original**, esse microfone volta a ser ouvido quando você silencia ou desconecta o celular. Para silenciar todas as fontes, desative a entrada do microfone no próprio jogo.

## Um efeito para vários aplicativos

Na mesma sessão do Windows, até 16 fontes locais podem enviar áudio ao mixer compartilhado por um canal nomeado restrito ao usuário atual. Tanto o VoxLane quanto o MixDeck podem iniciar o processo auxiliar automaticamente. Ele é encerrado pouco depois que a última fonte se desconecta. O SDK permite enviar áudio PCM e consultar o status e os níveis. Os aplicativos clientes não recebem o áudio bruto do microfone.

- [Primeiros passos, pacote NuGet e C#](../../SDK/README.md)
- [Exemplo em Python](../../SDK/samples/python/tone.py) · [Protocolo](../../SDK/PROTOCOL.md) · [Licença MIT do SDK](../../SDK/LICENSE)

O efeito requer um dispositivo de gravação ativo e compatível com os efeitos de áudio do Windows habilitados. Se o driver já ocupar o espaço reservado ao efeito, o processamento pode não funcionar. A captura sem processamento e alguns modos exclusivos também podem ignorar o efeito. A configuração preserva os efeitos de terceiros já instalados.

Alterar o APO exige uma autorização de administrador à parte e reinicia o serviço de áudio do Windows. Desinstalar o VoxLane mantém o efeito compartilhado. Remova-o pelos ajustes do APO somente quando nenhum outro aplicativo precisar dele.

## Mais informações

[Solução de problemas](../Setup.md) · [Segurança e privacidade](../../SECURITY.md) · [Compilação e testes](../Build.md) · [Avisos de componentes](../../THIRD_PARTY_NOTICES.md) · [Histórico de versões](../../CHANGELOG.md)

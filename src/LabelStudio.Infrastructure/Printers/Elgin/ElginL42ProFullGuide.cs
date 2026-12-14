using LabelStudio.Application.Printing;

namespace LabelStudio.Infrastructure.Printers.Elgin;

/// <summary>Resumo do manual do usuário da L42 Pro Full (Elgin, revisão de abril de 2022) para consulta dentro do aplicativo.</summary>
internal static class ElginL42ProFullGuide
{
    public static PrinterGuide Create() => new(
        [
            new PrinterGuideSection("Antes de imprimir",
            [
                new("Coloque o rolo", "Passe a etiqueta por baixo das guias laterais e deslize a guia direita até encostar na borda do papel, sem folga."),
                new("Posicione o sensor", "Todo à esquerda, posição de fábrica, para etiquetas com espaço entre elas (gap). Deslocado para a direita, ele trabalha por reflexão e o tipo de etiqueta deve ser Tarja preta."),
                new("Escolha o método", "Com ribbon instalado, use Transferência térmica. Sem ribbon, use papel térmico e a opção Térmica direta."),
                new("Calibre o sensor", "Faça isso no primeiro uso e sempre que trocar por uma etiqueta de altura diferente."),
            ]),
            new PrinterGuideSection("Botão FEED",
            [
                new("Um toque", "Avança uma etiqueta. Durante a impressão, pausa e continua."),
                new("Segurar e soltar após 1 piscada verde", "Imprime o autoteste, que mostra a configuração e a versão do firmware."),
                new("Segurar e soltar após 2 piscadas", "Calibra o sensor. Deu certo quando as luzes RIBBON e ETIQUETA piscam rapidamente no final. Se não piscarem, a impressora passa a tratar o papel como contínuo: confira a guia e o sensor e repita."),
                new("Segurar e soltar após 3 piscadas", "Volta a porta serial para 9600 bps."),
                new("Segurar e soltar após 4 piscadas", "Restaura a configuração de fábrica."),
            ]),
            new PrinterGuideSection("Luzes do painel",
            [
                new("Verde acesa", "Pronta para imprimir."),
                new("Verde piscando", "Em pausa, ou esperando a retirada da etiqueta no Peel Off. Pressione FEED para continuar."),
                new("ETIQUETA piscando (vermelha)", "As etiquetas acabaram ou o sensor não as encontra. Recoloque o rolo e calibre."),
                new("RIBBON piscando (laranja)", "O ribbon acabou ou o sensor não o encontra."),
                new("RIBBON acesa (laranja)", "Aviso: a impressora está em Térmica direta, mas há ribbon instalado."),
                new("Todas piscando juntas", "A cabeça está quente demais. Aguarde pelo menos 3 minutos."),
            ]),
            new PrinterGuideSection("Se a impressão não sai como deveria",
            [
                new("Etiquetas saem em branco", "Confira se o método combina com o material e se o ribbon foi instalado como mostra o capítulo 7.3 do manual."),
                new("Saem letras e símbolos soltos", "A linguagem escolhida não foi reconhecida. Firmwares antigos podem não ter ZPL: use EPL2 ou o driver do Windows, ou atualize o firmware com o utilitário da Elgin."),
                new("A posição muda de uma etiqueta para outra", "Calibre o sensor e confira se o tamanho da etiqueta no editor é o mesmo do rolo."),
                new("Sai sempre deslocada", "Use o assistente de calibração desta tela: ele mede e corrige a posição."),
                new("Sai clara ou falhada", "Aumente a densidade aos poucos. Se continuar, desligue a impressora, espere a cabeça esfriar e limpe-a com algodão levemente umedecido em álcool isopropílico."),
            ]),
        ],
        "Resumo do manual do usuário da Elgin L42 Pro Full (revisão de abril de 2022). Em caso de dúvida, siga o manual.");
}

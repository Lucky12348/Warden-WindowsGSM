using Discord;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WindowsGSM.DiscordBot
{
    // Équivalent C# de src/ui.js du bot de référence (wgsmd-panel-bot) : les embeds/contenu
    // classiques ne permettent aucun contrôle d'espacement. Components V2 (ContainerBuilder +
    // TextDisplay + Separator) donne de vrais espacements et une barre de couleur, au prix de
    // ne plus pouvoir utiliser `content`/`embeds` sur le même message (flag ComponentsV2 requis).
    internal static class MessageStyle
    {
        public static class Colors
        {
            public static readonly Color Brand = new Color(0x58, 0x65, 0xF2);
            public static readonly Color Success = new Color(0x57, 0xF2, 0x87);
            public static readonly Color Warning = new Color(0xFE, 0xE7, 0x5C);
            public static readonly Color Danger = new Color(0xED, 0x42, 0x45);
            public static readonly Color Neutral = new Color(0x99, 0xAA, 0xB5);
        }

        public class StyledMessage
        {
            public MessageComponent Components { get; set; }
            public MessageFlags Flags { get; set; }
        }

        // `text` : paragraphes séparés par une ligne vide, chacun devient un bloc TextDisplay
        // séparé par un Separator (au lieu d'un fragile retour à la ligne markdown).
        public static StyledMessage Styled(string text, Color color, IEnumerable<IEnumerable<IMessageComponentBuilder>> actionRows = null, bool ephemeral = false)
        {
            var container = new ContainerBuilder().WithAccentColor(color);

            string[] blocks = Regex.Split(text, @"\n{2,}");
            for (int i = 0; i < blocks.Length; i++)
            {
                if (i > 0)
                {
                    container.WithSeparator(SeparatorSpacingSize.Large);
                }
                container.WithTextDisplay(blocks[i]);
            }

            if (actionRows != null)
            {
                foreach (var row in actionRows)
                {
                    container.WithSeparator(SeparatorSpacingSize.Large);
                    container.WithActionRow(row);
                }
            }

            MessageComponent components = new ComponentBuilderV2().AddComponent(container).Build();

            MessageFlags flags = MessageFlags.ComponentsV2;
            if (ephemeral) { flags |= MessageFlags.Ephemeral; }

            return new StyledMessage { Components = components, Flags = flags };
        }
    }
}

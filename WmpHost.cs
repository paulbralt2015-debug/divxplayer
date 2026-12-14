using System.Windows.Forms;

namespace DivXPlayerModern
{
    /// <summary>
    /// Héberge le contrôle d'origine du lecteur : Windows Media Player 6.4
    /// (msdxm.ocx, "MediaPlayer.MediaPlayer.1"), basé sur DirectShow.
    /// C'est exactement le composant qui lit la vidéo et l'audio dans
    /// DivX Operational Player 1.2 : le moteur n'est ni remplacé ni modifié.
    /// </summary>
    internal sealed class WmpHost : AxHost
    {
        public const string Clsid = "22D6F312-B0F6-11D0-94AB-0080C74C7E95";

        public WmpHost() : base(Clsid)
        {
        }
    }
}

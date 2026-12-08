using UnityEngine;

namespace Planetitas
{
    /// <summary>Niveles de dificultad. Cada uno guarda su propio récord.</summary>
    public enum Dificultad { MuyFacil, Facil, Normal, Dificil }

    public static class DificultadExtensions
    {
        const string RecordKeyPrefix = "Planetitas_BestHeight_";

        public static string Nombre(this Dificultad d) => d switch
        {
            Dificultad.MuyFacil => "MUY FÁCIL",
            Dificultad.Facil => "FÁCIL",
            Dificultad.Normal => "NORMAL",
            _ => "DIFÍCIL",
        };

        public static float Record(this Dificultad d) => PlayerPrefs.GetFloat(RecordKeyPrefix + d, 0f);

        public static void GuardarRecord(this Dificultad d, float altura)
        {
            PlayerPrefs.SetFloat(RecordKeyPrefix + d, altura);
            PlayerPrefs.Save();
        }

        public static void BorrarRecord(this Dificultad d)
        {
            PlayerPrefs.DeleteKey(RecordKeyPrefix + d);
            PlayerPrefs.Save();
        }
    }
}

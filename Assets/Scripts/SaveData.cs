using UnityEngine;


[System.Serializable]
public class SaveData
{
    public int score;
    public int life;
    public Vector3 playerPosition;
    public int bolitas;       // bolitas para comprar salsas
    public int enemiesLeft;   // enemigos que quedaban en la oleada (0 = oleada entera / entre oleadas)
    public int wave;   // oleada que se retoma al cargar (0 = partida antigua, sin oleada)
}
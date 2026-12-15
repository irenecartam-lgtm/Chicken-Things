using UnityEngine;

// SAVEDATA: los datos que se guardan de una partida (solo datos, sin logica).
// SaveSystem la convierte a texto (JSON) y la escribe en un archivo; GameManager la rellena al guardar
// y la lee al cargar. [Serializable] es lo que permite a Unity convertirla a JSON.
[System.Serializable]
public class SaveData
{
    public int score;         // puntos
    public int life;          // vida actual
    public Vector3 playerPosition;   // donde estaba el jugador
    public int bolitas;       // bolitas para comprar salsas
    public int enemiesLeft;   // enemigos que quedaban en la oleada (0 = oleada entera / entre oleadas)
    public int wave;   // oleada que se retoma al cargar (0 = partida antigua, sin oleada)
}
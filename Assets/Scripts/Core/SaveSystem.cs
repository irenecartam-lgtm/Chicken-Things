using UnityEngine;
using System.IO;
// SAVESYSTEM: guarda y carga la partida en un archivo "savegame.json".
// Es una clase estatica: se usa directamente (SaveSystem.Save(...)) sin ponerla en ningun objeto.
// Quien la usa: GameManager (teclas K / L) y MainMenu (boton Cargar partida).
public static class SaveSystem
{
    // Ruta del archivo de guardado: una carpeta propia del juego en cada ordenador (persistentDataPath).
    private static string SavePath {
        get { return Path.Combine(Application.persistentDataPath, "savegame.json"); }
    
    }

    // Guarda: convierte los datos a texto JSON y lo escribe en el archivo.
    public static void Save(SaveData data) {
        string json = JsonUtility.ToJson(data, true);
        File.WriteAllText(SavePath, json);
        Debug.Log("Gamefile saved in:" + SavePath);
    }

    // Carga: lee el archivo y lo convierte otra vez en datos. Devuelve null si no hay partida guardada.
    public static SaveData Load() {
        if (!File.Exists(SavePath)) {
            Debug.Log("No saved files");
            return null;
        }

        string json = File.ReadAllText(SavePath);
        return JsonUtility.FromJson<SaveData>(json);
    }

    // true si existe una partida guardada (el menu lo usa para activar "Cargar partida").
    public static bool HasSave() {
        return File.Exists(SavePath);
    }

    // Borra la partida guardada.
    public static void Delete() {
        if (File.Exists(SavePath)) {
            File.Delete(SavePath);
        
        }
    
    }

}
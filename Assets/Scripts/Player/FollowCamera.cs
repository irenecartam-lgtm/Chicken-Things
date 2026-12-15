using UnityEngine;
 // FOLLOWCAMERA: camara sencilla de tercera persona que sigue a un objetivo con suavizado.
// NOTA: es la camara ANTIGUA. Ninguna escena ni prefab la usa ya: la sustituye CameraController
// (primera/tercera persona con raton). Se puede borrar sin problema.
public class FollowCamera : MonoBehaviour
{
    public Transform target;        // a quien sigue la camara
    public Vector3 offset = new Vector3(0f, 3f, -6f);   // posicion respecto al objetivo (arriba y detras)
    public float smoothSpeed = 5f;  // mas alto = la camara llega antes (menos suave)
 
    [Tooltip("Altura del punto al que mira la camara, sobre el pivote del objetivo.")]
    public float lookHeight = 0.5f;
 
    // LateUpdate: se mueve despues de que el jugador ya se haya movido, para no temblar.
    void LateUpdate()
    {
        if (target == null) return;
 
        Vector3 desiredPosition = target.position + offset;
        transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        transform.LookAt(target.position + Vector3.up * lookHeight);
    }
}
 
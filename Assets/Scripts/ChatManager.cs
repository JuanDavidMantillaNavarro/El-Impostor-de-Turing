using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ChatSimulador : MonoBehaviour
{
    [Header("Configuración de Rol")]
    public bool esModoImpostor = false;       // TRUE solo en Screen_05_InGame_Impostor
    public UIFlowController flujo;

    [Header("Referencias de Chat")]
    public TMP_InputField inputMensaje;
    public GameObject botonEnviar;
    public Transform contenedorMensajes;
    public GameObject prefabMensaje;
    public ScrollRect scrollRect;

    [Header("Navegación de Canales")]
    public TextMeshProUGUI txtTituloCanal;

    private struct MensajeData { public string texto; public Color32 color; }

    private static readonly Color32 Verde = new Color32(0, 255, 102, 255);
    private static readonly Color32 Ambar = new Color32(255, 176, 0, 255);
    private static readonly Color32 Rojo = new Color32(255, 80, 80, 255);

    private List<ChannelInfo> canales = new List<ChannelInfo>();
    private Dictionary<string, List<MensajeData>> historiales = new Dictionary<string, List<MensajeData>>();
    private int indice = 0;
    private bool listenerPuesto = false;

    public string CanalActualId => canales.Count > 0 ? canales[indice].id : null;

    void Start()
    {
        if (!listenerPuesto) { inputMensaje.onSubmit.AddListener(ProcesarEnvio); listenerPuesto = true; }
    }

    // El flujo la llama una vez al empezar el debate, con los canales que decide el servidor
    public void Configurar(List<ChannelInfo> lista)
    {
        canales = lista;
        historiales.Clear();
        foreach (var c in canales) historiales[c.id] = new List<MensajeData>();
        indice = 0;
        if (!listenerPuesto && inputMensaje != null) { inputMensaje.onSubmit.AddListener(ProcesarEnvio); listenerPuesto = true; }
        ActualizarVistaCanal();
    }

    public void AgregarMensaje(MessageInfo m)
    {
        if (!historiales.ContainsKey(m.channel)) return;

        string hora = DateTimeOffset.FromUnixTimeSeconds((long)m.ts).ToLocalTime().ToString("HH:mm:ss");
        string remitente; Color32 color;

        if (m.who == "me")
        {
            remitente = "TÚ";
            color = esModoImpostor ? Ambar : Verde;
        }
        else if (esModoImpostor)
        {
            remitente = m.who == "ai" ? "IA" : "DETECTIVE";
            color = m.who == "ai" ? Ambar : Verde;
        }
        else
        {
            remitente = "SUJETO " + m.channel;
            color = Ambar;
        }

        var data = new MensajeData { texto = $"[{hora}] {remitente}: {m.text}", color = color };
        historiales[m.channel].Add(data);

        if (CanalActualId == m.channel)
        {
            Instanciar(data);
            BajarScroll();
        }
    }

    public void SiguienteCanal()
    {
        if (canales.Count == 0) return;
        indice = (indice + 1) % canales.Count;
        ActualizarVistaCanal();
    }

    public void CanalAnterior()
    {
        if (canales.Count == 0) return;
        indice = (indice - 1 + canales.Count) % canales.Count;
        ActualizarVistaCanal();
    }

    private void ActualizarVistaCanal()
    {
        if (canales.Count == 0) return;
        var canal = canales[indice];

        if (txtTituloCanal != null)
            txtTituloCanal.text = esModoImpostor ? canal.label : $"[ SUJETO {canal.label} ]";

        if (inputMensaje != null) inputMensaje.gameObject.SetActive(canal.writable);
        if (botonEnviar != null) botonEnviar.SetActive(canal.writable);

        foreach (Transform hijo in contenedorMensajes) Destroy(hijo.gameObject);
        foreach (var msg in historiales[canal.id]) Instanciar(msg);
        BajarScroll();
    }

    public void EnviarDesdeBoton() { ProcesarEnvio(inputMensaje.text); }

    private void ProcesarEnvio(string texto)
    {
        if (canales.Count == 0 || !canales[indice].writable) return;
        if (string.IsNullOrWhiteSpace(texto)) return;

        string canalId = canales[indice].id;
        string limpio = texto.Trim();
        inputMensaje.text = "";
        inputMensaje.ActivateInputField();

        // El mensaje aparece cuando el servidor lo confirma (llega por el polling)
        StartCoroutine(BackendClient.EnviarMensaje(BackendClient.RoomCode(), canalId, limpio,
            () => { if (flujo != null) flujo.PollAhora(); },
            e => AvisoLocal("No se envió: " + e)));
    }

    private void AvisoLocal(string txt)
    {
        Instanciar(new MensajeData { texto = "[sistema] " + txt, color = Rojo });
        BajarScroll();
    }

    private void Instanciar(MensajeData data)
    {
        GameObject obj = Instantiate(prefabMensaje, contenedorMensajes);
        var comp = obj.GetComponent<TextMeshProUGUI>();
        if (comp != null) { comp.text = data.texto; comp.color = data.color; }
    }

    private void BajarScroll()
    {
        Canvas.ForceUpdateCanvases();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 0f;
    }
}
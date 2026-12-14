namespace SbModKit.Edit;

/// <summary>Pedido de edição que não dá para atender; a mensagem vai direto para a tela.</summary>
public sealed class EditException(string message) : Exception(message);

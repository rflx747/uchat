using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text.Json;

namespace Uchat.Shared;

public enum PacketType
{
    SystemNotice,
    RegisterRequest,
    LoginRequest,
    TokenLoginRequest,
    AuthResponse,
    LogoutRequest,
    CreateGroupRequest,
    CreateGroupResponse,
    GetChatsRequest,
    GetChatsResponse,
    CreateChatRequest,
    ChatCreated,
    SendMessageRequest,
    NewMessage,
    GetMessagesRequest,
    GetMessagesResponse,
    AddGroupMemberRequest,
    AddGroupMemberResponse,
    GetGroupMembersRequest,
    GetGroupMembersResponse,
    SetChatPinRequest,
    SetChatPinResponse,
    SetChatMuteRequest,
    SetChatMuteResponse,
    RenameGroupRequest,
    RenameGroupResponse,
    GroupRenamed,
    DeleteChatRequest,
    DeleteChatResponse,
    ChatDeleted,
    EditMessageRequest,
    EditMessageResponse,
    MessageEdited,
    DeleteMessageRequest,
    DeleteMessageResponse,
    MessageDeleted,
    SendFileRequest,
    SendFileResponse,
    DownloadFileRequest,
    DownloadFileResponse,
    CreateEventRequest,
    CreateEventResponse,
    GetEventsRequest,
    GetEventsResponse,
    DeleteEventRequest,
    DeleteEventResponse,
    GetMyGroupsRequest,
    GetMyGroupsResponse,
    GetTasksRequest,
    GetTasksResponse,
    CreateTaskRequest,
    CreateTaskResponse,
    UpdateTaskRequest,
    UpdateTaskResponse,
    DeleteTaskRequest,
    DeleteTaskResponse,
    SubmitTaskRequest,
    SubmitTaskResponse,
    LeaveGroupRequest,
    LeaveGroupResponse,
    GroupRoleUpdated,
    RemoveGroupMemberRequest,
    RemoveGroupMemberResponse,
    GetContactsRequest,
    GetContactsResponse,
    AddContactRequest,
    AddContactResponse,
    RemoveContactRequest,
    RemoveContactResponse,
    UserStatusChanged,
    SetStatusRequest,
    SetStatusResponse,
    UpdateProfileRequest,
    UpdateProfileResponse,
    UpdateUsernameRequest,
    UpdateUsernameResponse,
    UserUsernameChanged,
    MarkChatReadRequest,
    MarkChatReadResponse,
    UploadTaskFileRequest,
    UploadTaskFileResponse,
    DownloadTaskFileRequest,
    DownloadTaskFileResponse,
    GetAssignedTasksRequest,
    GetAssignedTasksResponse,
    ReviewTaskRequest,
    ReviewTaskResponse,
    TasksUpdated,
    DeleteAssignedTaskRequest,
    DeleteAssignedTaskResponse,
    UpdateMemberRoleRequest,
    UpdateMemberRoleResponse,
    MemberRoleUpdated,
    TypingStatus,
    UploadAvatarRequest,
    UploadAvatarResponse,
    DeleteAvatarRequest,
    DeleteAvatarResponse,
    GetAvatarRequest,
    GetAvatarResponse,
    UserAvatarUpdated,
    UpdateAssignedTaskRequest,
    UpdateAssignedTaskResponse,
    ChatReadUpdated,
    PinMessageRequest,
    PinMessageResponse,
    MessagePinned,
    ForwardMessageRequest,
    ForwardMessageResponse,
    ToggleReactionRequest,
    ToggleReactionResponse,
    MessageReactionsUpdated,
    GetPrivacySettingsRequest,
    GetPrivacySettingsResponse,
    UpdatePrivacySettingsRequest,
    UpdatePrivacySettingsResponse,
    BlockUserRequest,
    BlockUserResponse,
    UnblockUserRequest,
    UnblockUserResponse,
    GetUserProfileRequest,
    GetUserProfileResponse,
    UserProfileUpdated,
    GetCommentsRequest,
    GetCommentsResponse,
    AddCommentRequest,
    AddCommentResponse,
    CommentAdded,
    SearchChannelsRequest,
    SearchChannelsResponse,
    SubscribeChannelRequest,
    SubscribeChannelResponse,
    GetFilesRequest,
    GetFilesResponse
}

public class Packet
{
    public PacketType Type { get; set; }
    public string Sender { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }

    public string? Payload { get; set; }

    public static Packet Create<T>(PacketType type, T payload) => new()
    {
        Type = type,
        Payload = JsonSerializer.Serialize(payload),
        SentAt = DateTime.UtcNow
    };

    public T? GetPayload<T>() =>
        string.IsNullOrEmpty(Payload) ? default : JsonSerializer.Deserialize<T>(Payload);
}

public static class PacketTransport
{
    public static async Task SendPacketAsync(NetworkStream stream, Packet packet, CancellationToken cancellationToken = default)
    {
        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(packet);
        byte[] lengthPrefix = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lengthPrefix, jsonBytes.Length);

        await stream.WriteAsync(lengthPrefix, cancellationToken);
        await stream.WriteAsync(jsonBytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    public static async Task<Packet?> ReceivePacketAsync(NetworkStream stream, CancellationToken cancellationToken = default)
    {
        byte[] lengthPrefix = new byte[4];
        try
        {
            await stream.ReadExactlyAsync(lengthPrefix, cancellationToken);
        }
        catch (EndOfStreamException)
        {
            return null;
        }

        int payloadLength = BinaryPrimitives.ReadInt32BigEndian(lengthPrefix);
        if (payloadLength <= 0 || payloadLength > 25 * 1024 * 1024)
        {
            return null;
        }

        byte[] jsonBytes = new byte[payloadLength];
        await stream.ReadExactlyAsync(jsonBytes, cancellationToken);

        return JsonSerializer.Deserialize<Packet>(jsonBytes);
    }
}

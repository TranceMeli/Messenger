using Messenger.Application.Common;
using Messenger.Application.Matching;
using Messenger.Application.Messaging;
using Messenger.Domain.Groups;
using Messenger.Domain.Matching;
using Messenger.Domain.Messaging;
using Messenger.Domain.Safety;
using Messenger.Infrastructure.Persistence;
using Messenger.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Messenger.Tests.Matching.Profiles;

namespace Messenger.Tests.Messaging;

/// <summary>Datenmodell, Bereitstellung und Zugriffsprüfung der Unterhaltungen gegen eine frische Datenbank je Test.</summary>
public sealed class ConversationFoundationTests : IDisposable
{
    private readonly ApiFactory _factory = new();
    private static readonly DateTime Start = new(2026, 11, 25, 8, 0, 0, DateTimeKind.Utc);
    private int _counter;

    public void Dispose() => _factory.Dispose();

    // --- Hilfen ------------------------------------------------------------------------------------------------

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<Guid> AddUserAsync() =>
        WithDbAsync(async db =>
        {
            var number = ++_counter;
            var user = new ApplicationUser { UserName = $"u{number}", Email = $"u{number}@example.test" };
            db.Users.Add(user);
            await db.SaveChangesAsync();
            return user.Id;
        });

    private Task<Guid> AddGroupAsync() =>
        WithDbAsync(async db =>
        {
            var group = new Group { Name = "Testgruppe", TargetSize = 8, CreatedAt = Start, LastActivityAt = Start };
            db.Groups.Add(group);
            await db.SaveChangesAsync();
            return group.Id;
        });

    private Task AddMemberAsync(Guid group, Guid user, GroupMemberStatus status = GroupMemberStatus.Active, int joinedMinutes = 0) =>
        WithDbAsync(async db =>
        {
            db.GroupMembers.Add(new GroupMember
            {
                GroupId = group, UserId = user, Role = GroupRole.Member, Status = status, JoinedAt = Start.AddMinutes(joinedMinutes),
                LeftAt = status == GroupMemberStatus.Active ? null : Start.AddMinutes(joinedMinutes + 5),
            });
            await db.SaveChangesAsync();
            return 0;
        });

    private Task<Guid> GroupChatAsync(Guid group) =>
        WithScopeAsync(s => s.GetRequiredService<IConversationProvisioner>().EnsureForGroupAsync(group, CancellationToken.None));

    private Task<Guid> DirectChatAsync(Guid a, Guid b) =>
        WithScopeAsync(s => s.GetRequiredService<IConversationProvisioner>().EnsureDirectAsync(a, b, CancellationToken.None));

    private Task<ConversationAccess?> AccessAsync(Guid user, Guid conversation) =>
        WithScopeAsync(s => s.GetRequiredService<IConversationAuthorizer>().GetAccessAsync(user, conversation, CancellationToken.None));

    private Task<Result<ConversationAccess>> RequireRead(Guid user, Guid conversation) =>
        WithScopeAsync(s => s.GetRequiredService<IConversationAuthorizer>().RequireReadAsync(user, conversation, CancellationToken.None));

    private Task<Result<ConversationAccess>> RequireWrite(Guid user, Guid conversation) =>
        WithScopeAsync(s => s.GetRequiredService<IConversationAuthorizer>().RequireWriteAsync(user, conversation, CancellationToken.None));

    private static void AssertError(Result result, ErrorCode expected)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(expected, result.Error!.Code);
    }

    private Task BlockAsync(Guid blocker, Guid blocked) =>
        WithDbAsync(async db =>
        {
            db.UserBlocks.Add(new UserBlock { BlockerId = blocker, BlockedUserId = blocked, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

    /// <summary>Zwei Personen in einer gemeinsamen Gruppe mit privater Unterhaltung.</summary>
    private async Task<(Guid A, Guid B, Guid Group, Guid Chat)> PairAsync()
    {
        var a = await AddUserAsync();
        var b = await AddUserAsync();
        var group = await AddGroupAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        return (a, b, group, await DirectChatAsync(a, b));
    }

    // --- Sortierung des Paars ----------------------------------------------------------------------------------

    [Fact]
    public void A_pair_is_sorted_the_same_way_regardless_of_the_order_it_is_given_in()
    {
        for (var i = 0; i < 200; i++)
        {
            var x = Guid.NewGuid();
            var y = Guid.NewGuid();

            Assert.Equal(Conversation.Sorted(x, y), Conversation.Sorted(y, x));
        }
    }

    [Fact]
    public async Task The_sorting_matches_the_database_comparison_so_the_check_constraint_always_holds()
    {
        // Würde die Sortierung anders als die Datenbank vergleichen, verletzte etwa jede zweite Unterhaltung die Prüfung.
        var users = new List<Guid>();
        for (var i = 0; i < 12; i++)
        {
            users.Add(await AddUserAsync());
        }

        await WithDbAsync(async db =>
        {
            for (var i = 0; i < users.Count - 1; i++)
            {
                db.Conversations.Add(Conversation.Direct(users[i], users[i + 1], Start));
            }

            await db.SaveChangesAsync();
            return 0;
        });

        Assert.Equal(users.Count - 1, await WithDbAsync(db => db.Conversations.CountAsync()));
    }

    // --- Schema ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_group_conversation_without_a_group_is_rejected_by_the_database()
    {
        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(new Conversation { Type = ConversationType.Group, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
    }

    [Fact]
    public async Task A_direct_conversation_with_unsorted_people_is_rejected_by_the_database()
    {
        var x = await AddUserAsync();
        var y = await AddUserAsync();
        var (a, b) = Conversation.Sorted(x, y);

        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(new Conversation { Type = ConversationType.Direct, UserAId = b, UserBId = a, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
    }

    [Fact]
    public async Task A_direct_conversation_with_the_same_person_twice_is_rejected_by_the_database()
    {
        var x = await AddUserAsync();

        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(new Conversation { Type = ConversationType.Direct, UserAId = x, UserBId = x, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
    }

    [Fact]
    public async Task A_conversation_cannot_be_both_group_and_direct()
    {
        var group = await AddGroupAsync();
        var x = await AddUserAsync();
        var y = await AddUserAsync();
        var (a, b) = Conversation.Sorted(x, y);

        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(new Conversation { Type = ConversationType.Group, GroupId = group, UserAId = a, UserBId = b, CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
    }

    [Fact]
    public async Task A_group_has_at_most_one_chat_and_a_pair_at_most_one_conversation()
    {
        var group = await AddGroupAsync();
        var x = await AddUserAsync();
        var y = await AddUserAsync();
        await WithDbAsync(async db =>
        {
            db.Conversations.Add(Conversation.ForGroup(group, Start));
            db.Conversations.Add(Conversation.Direct(x, y, Start));
            await db.SaveChangesAsync();
            return 0;
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(Conversation.ForGroup(group, Start));
            await db.SaveChangesAsync();
            return 0;
        }));
        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Conversations.Add(Conversation.Direct(y, x, Start));
            await db.SaveChangesAsync();
            return 0;
        }));
    }

    [Fact]
    public async Task Message_numbers_are_unique_per_conversation_and_client_ids_per_sender()
    {
        var (a, b, _, chat) = await PairAsync();
        var clientId = Guid.NewGuid();
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = a, Seq = 1, ClientMessageId = clientId, Body = "Hallo", CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

        // Gleiche Nummer in derselben Unterhaltung.
        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = b, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "x", CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
        // Dieselbe Client-ID desselben Absenders.
        await Assert.ThrowsAsync<DbUpdateException>(() => WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = a, Seq = 2, ClientMessageId = clientId, Body = "x", CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        }));
        // Dieselbe Client-ID eines anderen Absenders ist erlaubt.
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = b, Seq = 2, ClientMessageId = clientId, Body = "y", CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });
    }

    [Fact]
    public async Task Deleting_a_group_removes_its_chat_and_messages()
    {
        var a = await AddUserAsync();
        var group = await AddGroupAsync();
        await AddMemberAsync(group, a);
        var chat = await GroupChatAsync(group);
        await WithDbAsync(async db =>
        {
            db.Messages.Add(new Message { ConversationId = chat, SenderId = a, Seq = 1, ClientMessageId = Guid.NewGuid(), Body = "x", CreatedAt = Start });
            await db.SaveChangesAsync();
            return 0;
        });

        await WithDbAsync(async db =>
        {
            await db.Groups.Where(g => g.Id == group).ExecuteDeleteAsync();
            return 0;
        });

        Assert.Equal(0, await WithDbAsync(db => db.Conversations.CountAsync()));
        Assert.Equal(0, await WithDbAsync(db => db.Messages.CountAsync()));
    }

    // --- Bereitstellung ----------------------------------------------------------------------------------------

    [Fact]
    public async Task The_group_chat_is_created_once_and_found_again()
    {
        var group = await AddGroupAsync();

        var first = await GroupChatAsync(group);
        var second = await GroupChatAsync(group);

        Assert.Equal(first, second);
        var chat = await WithDbAsync(db => db.Conversations.SingleAsync());
        Assert.Equal(ConversationType.Group, chat.Type);
        Assert.Equal(group, chat.GroupId);
        Assert.Equal(0, chat.LastSeq);
        Assert.Null(chat.LastMessageAt);
    }

    [Fact]
    public async Task Parallel_requests_for_the_same_group_create_exactly_one_chat()
    {
        var group = await AddGroupAsync();

        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => GroupChatAsync(group)));

        Assert.Single(ids.Distinct());
        Assert.Equal(1, await WithDbAsync(db => db.Conversations.CountAsync()));
    }

    [Fact]
    public async Task A_private_conversation_is_the_same_for_both_orders_and_parallel_requests()
    {
        var x = await AddUserAsync();
        var y = await AddUserAsync();

        var ids = await Task.WhenAll(
            DirectChatAsync(x, y), DirectChatAsync(y, x), DirectChatAsync(x, y), DirectChatAsync(y, x));

        Assert.Single(ids.Distinct());
        Assert.Equal(1, await WithDbAsync(db => db.Conversations.CountAsync()));
    }

    [Fact]
    public async Task Different_pairs_get_different_conversations()
    {
        var x = await AddUserAsync();
        var y = await AddUserAsync();
        var z = await AddUserAsync();

        Assert.NotEqual(await DirectChatAsync(x, y), await DirectChatAsync(x, z));
    }

    [Fact]
    public async Task Nobody_can_have_a_private_conversation_with_themselves()
    {
        var x = await AddUserAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => DirectChatAsync(x, x));
    }

    [Fact]
    public async Task A_group_formed_by_the_matching_run_gets_its_chat_in_the_same_step()
    {
        int[] interests = [Zeichnen, Musik, Fotografie];
        for (var i = 0; i < 4; i++)
        {
            await WithDbAsync(async db =>
            {
                var number = ++_counter;
                var user = new ApplicationUser { UserName = $"w{number}", Email = $"w{number}@example.test" };
                db.Users.Add(user);
                await db.SaveChangesAsync();
                db.UserInterests.AddRange(interests.Select(id => new UserInterest { UserId = user.Id, InterestId = id, CreatedAt = Start }));
                db.MatchingPreferences.Add(new MatchingPreference
                {
                    UserId = user.Id, GroupSize = GroupSizePreference.Medium, AllowAssignments = true,
                    OnboardingCompletedAt = Start.AddMinutes(number), UpdatedAt = Start,
                });
                await db.SaveChangesAsync();
                return 0;
            });
        }

        await WithScopeAsync(s => s.GetRequiredService<IMatchingRunService>().RunAsync(CancellationToken.None));

        var group = await WithDbAsync(db => db.Groups.SingleAsync());
        var chat = await WithDbAsync(db => db.Conversations.SingleAsync());
        Assert.Equal(group.Id, chat.GroupId);
        // Beim ersten Zugriff wird der vorhandene Chat gefunden, nicht ein zweiter angelegt.
        Assert.Equal(chat.Id, await GroupChatAsync(group.Id));
    }

    // --- Zugriff: Gruppenchat ----------------------------------------------------------------------------------

    [Fact]
    public async Task Active_group_members_can_read_and_write_and_see_history_from_their_joining_date()
    {
        var user = await AddUserAsync();
        var group = await AddGroupAsync();
        await AddMemberAsync(group, user, joinedMinutes: 30);
        var chat = await GroupChatAsync(group);

        var access = await AccessAsync(user, chat);

        Assert.NotNull(access);
        Assert.Equal(ConversationType.Group, access!.Type);
        Assert.Equal(group, access.GroupId);
        Assert.Equal(Start.AddMinutes(30), access.VisibleFrom);
        Assert.True(access.CanWrite);
        Assert.True((await RequireRead(user, chat)).IsSuccess);
        Assert.True((await RequireWrite(user, chat)).IsSuccess);
    }

    [Fact]
    public async Task Strangers_have_no_access_to_a_group_chat()
    {
        var group = await AddGroupAsync();
        var stranger = await AddUserAsync();
        var chat = await GroupChatAsync(group);

        Assert.Null(await AccessAsync(stranger, chat));
        AssertError(await RequireRead(stranger, chat), ErrorCode.NotFound);
        AssertError(await RequireWrite(stranger, chat), ErrorCode.NotFound);
    }

    [Theory]
    [InlineData(GroupMemberStatus.Left)]
    [InlineData(GroupMemberStatus.Removed)]
    public async Task Former_members_lose_access_to_the_group_chat_completely(GroupMemberStatus status)
    {
        var user = await AddUserAsync();
        var group = await AddGroupAsync();
        await AddMemberAsync(group, user, status);
        var chat = await GroupChatAsync(group);

        AssertError(await RequireRead(user, chat), ErrorCode.NotFound);
        AssertError(await RequireWrite(user, chat), ErrorCode.NotFound);
    }

    [Fact]
    public async Task A_membership_in_one_group_gives_no_access_to_the_chat_of_another()
    {
        var user = await AddUserAsync();
        var mine = await AddGroupAsync();
        var other = await AddGroupAsync();
        await AddMemberAsync(mine, user);
        var otherChat = await GroupChatAsync(other);

        AssertError(await RequireRead(user, otherChat), ErrorCode.NotFound);
    }

    [Fact]
    public async Task An_unknown_conversation_looks_exactly_like_one_the_user_may_not_see()
    {
        var group = await AddGroupAsync();
        var stranger = await AddUserAsync();
        var chat = await GroupChatAsync(group);

        var existing = await RequireRead(stranger, chat);
        var missing = await RequireRead(stranger, Guid.NewGuid());

        Assert.Equal(existing.Error!.Code, missing.Error!.Code);
        Assert.Equal(existing.Error.Message, missing.Error.Message);
    }

    [Fact]
    public async Task Blocking_someone_does_not_cut_either_of_them_off_from_the_group_chat()
    {
        // Blockaden wirken im Gruppenchat nur auf die Anzeige (eingeklappt), nicht auf den Zugriff.
        var a = await AddUserAsync();
        var b = await AddUserAsync();
        var group = await AddGroupAsync();
        await AddMemberAsync(group, a);
        await AddMemberAsync(group, b);
        var chat = await GroupChatAsync(group);
        await BlockAsync(a, b);

        Assert.True((await RequireWrite(a, chat)).IsSuccess);
        Assert.True((await RequireWrite(b, chat)).IsSuccess);
    }

    // --- Zugriff: private Unterhaltung -------------------------------------------------------------------------

    [Fact]
    public async Task Both_people_can_read_and_write_while_they_share_a_group()
    {
        var (a, b, _, chat) = await PairAsync();

        foreach (var (me, other) in new[] { (a, b), (b, a) })
        {
            var access = await AccessAsync(me, chat);

            Assert.NotNull(access);
            Assert.Equal(ConversationType.Direct, access!.Type);
            Assert.Equal(other, access.OtherUserId);
            Assert.Null(access.VisibleFrom);
            Assert.True(access.CanWrite);
        }
    }

    [Fact]
    public async Task Third_parties_have_no_access_to_a_private_conversation()
    {
        var (_, _, group, chat) = await PairAsync();
        var third = await AddUserAsync();
        await AddMemberAsync(group, third);

        Assert.Null(await AccessAsync(third, chat));
        AssertError(await RequireRead(third, chat), ErrorCode.NotFound);
        AssertError(await RequireWrite(third, chat), ErrorCode.NotFound);
    }

    [Fact]
    public async Task Without_a_shared_group_the_history_stays_readable_but_writing_is_refused()
    {
        var (a, b, group, chat) = await PairAsync();
        await WithDbAsync(async db =>
        {
            var member = await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == b);
            member.Status = GroupMemberStatus.Left;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.True((await RequireRead(a, chat)).IsSuccess);
        Assert.True((await RequireRead(b, chat)).IsSuccess);
        Assert.False((await AccessAsync(a, chat))!.CanWrite);
        AssertError(await RequireWrite(a, chat), ErrorCode.Forbidden);
        AssertError(await RequireWrite(b, chat), ErrorCode.Forbidden);
    }

    [Fact]
    public async Task A_removed_member_cannot_keep_writing_privately_to_someone_from_that_group()
    {
        var (a, b, group, chat) = await PairAsync();
        await WithDbAsync(async db =>
        {
            var member = await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == b);
            member.Status = GroupMemberStatus.Removed;
            await db.SaveChangesAsync();
            return 0;
        });

        AssertError(await RequireWrite(a, chat), ErrorCode.Forbidden);
        AssertError(await RequireWrite(b, chat), ErrorCode.Forbidden);
    }

    [Fact]
    public async Task Sharing_any_group_is_enough_to_keep_writing()
    {
        var (a, b, group, chat) = await PairAsync();
        var second = await AddGroupAsync();
        await AddMemberAsync(second, a);
        await AddMemberAsync(second, b);
        await WithDbAsync(async db =>
        {
            var member = await db.GroupMembers.SingleAsync(m => m.GroupId == group && m.UserId == b);
            member.Status = GroupMemberStatus.Left;
            await db.SaveChangesAsync();
            return 0;
        });

        Assert.True((await RequireWrite(a, chat)).IsSuccess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_block_in_either_direction_makes_the_conversation_read_only_for_both(bool blockerIsFirst)
    {
        var (a, b, _, chat) = await PairAsync();
        await (blockerIsFirst ? BlockAsync(a, b) : BlockAsync(b, a));

        Assert.True((await RequireRead(a, chat)).IsSuccess);
        Assert.True((await RequireRead(b, chat)).IsSuccess);
        AssertError(await RequireWrite(a, chat), ErrorCode.Forbidden);
        AssertError(await RequireWrite(b, chat), ErrorCode.Forbidden);
    }

    [Fact]
    public async Task Lifting_the_block_makes_the_conversation_writable_again()
    {
        var (a, b, _, chat) = await PairAsync();
        await BlockAsync(a, b);
        AssertError(await RequireWrite(b, chat), ErrorCode.Forbidden);

        await WithDbAsync(async db =>
        {
            await db.UserBlocks.ExecuteDeleteAsync();
            return 0;
        });

        Assert.True((await RequireWrite(b, chat)).IsSuccess);
    }

    [Fact]
    public async Task The_refusal_does_not_reveal_whether_a_block_or_a_missing_group_is_the_reason()
    {
        var (a, b, _, blockedChat) = await PairAsync();
        await BlockAsync(a, b);

        var c = await AddUserAsync();
        var d = await AddUserAsync();
        var noGroupChat = await DirectChatAsync(c, d);

        var blocked = await RequireWrite(b, blockedChat);
        var noGroup = await RequireWrite(d, noGroupChat);

        Assert.Equal(blocked.Error!.Code, noGroup.Error!.Code);
        Assert.Equal(blocked.Error.Message, noGroup.Error.Message);
    }
}

using Telegami.Controls.Buttons;
using Telegami.Extensions;
using Telegami.MessageHandlers;
using Telegami.Scenes;
using Telegami.Sessions;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace Telegami.Example.Advanced.ImageCarousel
{
    /// <summary>Tracks the currently displayed image for a carousel session.</summary>
    public class ImageCarouselState
    {
        /// <summary>Gets or sets the zero-based index into the carousel’s image list.</summary>
        public int Index { get; set; }

        /// <summary>Gets or sets the ID of the photo message to edit when the user changes images.</summary>
        public int? ImageMessageId { get; set; }
    }

    /// <summary>Displays a sequence of photos in a single Telegram message with navigation buttons.</summary>
    public class ImageCarouselScene : Scene
    {
        /// <summary>Registers the entry handler and the previous, next, and done button handlers.</summary>
        public ImageCarouselScene()
        {
            Enter(Render);

            CallbackQuery("prev", HandlePrev, MessageHandlerOptions.PreventRemoveMarkupOptions);
            CallbackQuery("done", HandleDone);
            CallbackQuery("next", HandleNext, MessageHandlerOptions.PreventRemoveMarkupOptions);
        }

        /// <summary>Gets or sets the local image file paths in display order.</summary>
        public IReadOnlyList<string> Images { get; set; } = Array.Empty<string>();
        
        /// <summary>Displays the previous image, wrapping from the first image to the last.</summary>
        public Task HandlePrev(MessageContext ctx)
        {
            var state = ctx.Session.Get<ImageCarouselState>();
            state.Index--;
            if (state.Index < 0)
            {
                state.Index = Images.Count - 1;
            }
            ctx.Session.Set(state);

            return Render(ctx);
        }

        /// <summary>Displays the next image, wrapping from the last image to the first.</summary>
        public Task HandleNext(MessageContext ctx)
        {
            var state = ctx.Session.Get<ImageCarouselState>();
            state.Index++;
            if (state.Index >= Images.Count)
            {
                state.Index = 0;
            }
            ctx.Session.Set(state);

            return Render(ctx);
        }

        /// <summary>Leaves the carousel scene.</summary>
        public async Task HandleDone(MessageContext ctx)
        {
            await ctx.LeaveSceneAsync();
        }

        /// <summary>Sends the selected photo and navigation buttons, or edits the existing carousel message.</summary>
        public async Task Render(MessageContext ctx)
        {
            var state = ctx.Session.Get<ImageCarouselState>();
            var imageFilePath = Images[state.Index];

            await using var fileStream = new FileStream(imageFilePath, FileMode.Open, FileAccess.Read);
            var inputFile = InputFile.FromStream(fileStream);

            var btns = new TelegamiButtons
            {
                {("⬅️", "prev"), ("✅", "done"), ("➡️", "next") }
            };

            var inlineButtons = btns.ToInlineButtons();

            if (state.ImageMessageId != null)
            {
                var media = new InputMediaPhoto(inputFile);
                await ctx.Bot.Client.EditMessageMedia(ctx.Chat.Id, state.ImageMessageId.Value, media, replyMarkup: inlineButtons);
            }
            else
            {
                var message = await ctx.Bot.Client.SendPhoto(ctx.Chat.Id, inputFile, messageThreadId: ctx.Message.ResolveMessageThreadId(), replyMarkup: inlineButtons);
                state.ImageMessageId = message.Id;

                ctx.Session.Set(state);
            }
        }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using Xunit;
namespace Caliburn.Micro.Core.Tests
{
    public class EventAggregatorExtensionsTests
    {
        const int NumberOfMockTargets = 20;
        [Fact]
        public void SubscribeOnUIThread_CallsSubscribeWithUIThreadMarshaller()
        {
            var mockAggregator = new Mock<IEventAggregator>();
            var subscriber = new object();

            Func<Func<Task>, Task> capturedMarshaller = null;
            mockAggregator.Setup(x => x.Subscribe(subscriber, It.IsAny<Func<Func<Task>, Task>>()))
                .Callback<object, Func<Func<Task>, Task>>((_, m) => capturedMarshaller = m);

            mockAggregator.Object.SubscribeOnUIThread(subscriber);

            Assert.NotNull(capturedMarshaller);
            // UI thread marshaler returns a Task
            var taskSource = new TaskCompletionSource<bool>();
            var task = capturedMarshaller(() => { taskSource.SetResult(true); return taskSource.Task; });
            Assert.IsAssignableFrom<Task>(task);
        }

        [Fact]
        public async Task PublishOnCurrentThreadAsync_CallsPublishAsyncWithDirectMarshaller()
        {
            var eventAggregator = new EventAggregator();
            string message = "Test";
            using (var tokenSource = new CancellationTokenSource())
            {
                var cancellationToken = tokenSource.Token;
                var mockTarget1 = new Mock<IHandle<string>>();
                var mockTarget2 = new Mock<IHandle<string>>();
                eventAggregator.SubscribeOnPublishedThread(mockTarget1.Object);
                eventAggregator.SubscribeOnPublishedThread(mockTarget2.Object);
                await eventAggregator.PublishOnCurrentThreadAsync(message, cancellationToken);

                mockTarget1.Verify(x => x.HandleAsync(message, cancellationToken), Times.Once);
                mockTarget2.Verify(x => x.HandleAsync(message, cancellationToken), Times.Once);
            }
        }


        [Fact]
        public async Task PublishOnBackgroundThreadAsync_CallsPublishAsyncWithBackgroundMarshaller()
        {
            var eventAggregator = new EventAggregator();
            var message = new object();
            using (var tokenSource = new CancellationTokenSource())
            {
                var cancellationToken = tokenSource.Token;
                var mockTarget1 = new Mock<IHandle<object>>();
                eventAggregator.SubscribeOnPublishedThread(mockTarget1.Object);


                await eventAggregator.PublishOnBackgroundThreadAsync(message, cancellationToken);

                mockTarget1.Verify(x => x.HandleAsync(message, cancellationToken), Times.Once);
            }
        }

        [Fact]
        public async Task PublishOnCurrentThreadAsync_CallsHandleAsyncOnAllSubscribedTargets()
        {
            var eventAggregator = new EventAggregator();
            string message = "Test";
            using (var tokenSource = new CancellationTokenSource())
            {
                var cancellationToken = tokenSource.Token;

                // Create 20 mock targets
                var mockTargets = new Mock<IHandle<string>>[NumberOfMockTargets];
                for (int i = 0; i < mockTargets.Length; i++)
                {
                    mockTargets[i] = new Mock<IHandle<string>>();
                    eventAggregator.SubscribeOnPublishedThread(mockTargets[i].Object);
                }

                await eventAggregator.PublishOnCurrentThreadAsync(message, cancellationToken);

                // Verify HandleAsync was called on each
                foreach (var mockTarget in mockTargets)
                {
                    mockTarget.Verify(x => x.HandleAsync(message, cancellationToken), Times.Once);
                }
            }
        }

        [Fact]
        public async Task PublishOnBackgroundThreadAsync_WaitsForHandlersToComplete()
        {
            var eventAggregator = new EventAggregator();
            var handlerStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handlerCompletion = new TaskCompletionSource<bool>();
            var target = new Mock<IHandle<string>>();
            target.Setup(x => x.HandleAsync("Test", It.IsAny<CancellationToken>())).Returns(() =>
            {
                handlerStarted.SetResult(true);
                return handlerCompletion.Task;
            });
            eventAggregator.SubscribeOnPublishedThread(target.Object);

            var publishTask = eventAggregator.PublishOnBackgroundThreadAsync("Test");
            await handlerStarted.Task;
            var firstCompleted = await Task.WhenAny(publishTask, Task.Delay(200));

            Assert.NotSame(publishTask, firstCompleted);

            handlerCompletion.SetResult(true);
            await publishTask;
        }

        [Fact]
        public async Task PublishOnBackgroundThreadAsync_PropagatesHandlerException()
        {
            var eventAggregator = new EventAggregator();
            var target = new Mock<IHandle<string>>();
            target.Setup(x => x.HandleAsync("Test", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());
            eventAggregator.SubscribeOnPublishedThread(target.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(() => eventAggregator.PublishOnBackgroundThreadAsync("Test"));
        }

        [Fact]
        public async Task SubscribeOnBackgroundThread_PublisherWaitsForHandlersToComplete()
        {
            var eventAggregator = new EventAggregator();
            var handlerStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var handlerCompletion = new TaskCompletionSource<bool>();
            var target = new Mock<IHandle<string>>();
            target.Setup(x => x.HandleAsync("Test", It.IsAny<CancellationToken>())).Returns(() =>
            {
                handlerStarted.SetResult(true);
                return handlerCompletion.Task;
            });
            eventAggregator.SubscribeOnBackgroundThread(target.Object);

            var publishTask = eventAggregator.PublishOnCurrentThreadAsync("Test");
            await handlerStarted.Task;
            var firstCompleted = await Task.WhenAny(publishTask, Task.Delay(200));

            Assert.NotSame(publishTask, firstCompleted);

            handlerCompletion.SetResult(true);
            await publishTask;
        }

        [Fact]
        public async Task SubscribeOnBackgroundThread_PropagatesHandlerExceptionToPublisher()
        {
            var eventAggregator = new EventAggregator();
            var target = new Mock<IHandle<string>>();
            target.Setup(x => x.HandleAsync("Test", It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());
            eventAggregator.SubscribeOnBackgroundThread(target.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(() => eventAggregator.PublishOnCurrentThreadAsync("Test"));
        }
    }
}
